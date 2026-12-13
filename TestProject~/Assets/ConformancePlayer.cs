// SPDX-License-Identifier: Apache-2.0
// Independent C# runner for the pinned Apache upstream conformance protocol.
// Test-only reflection reaches the real package kernels, not a second solver implementation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using NeuralCloth;
using NeuralCloth.Unity;

public static class ConformancePlayer
{
    private sealed class Pack
    {
        public readonly Dictionary<string, Array> Data = new Dictionary<string, Array>();
        public float[] F(string name) => (float[])Data[name];
        public uint[] U(string name) => (uint[])Data[name];
        public bool Has(string name) => Data.ContainsKey(name);
        public Pack(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes); using var reader = new BinaryReader(stream);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "TNPK" || reader.ReadUInt32() != 1) throw new Exception("Invalid TNPK header");
            uint records = reader.ReadUInt32();
            for (uint r = 0; r < records; r++)
            {
                int length = checked((int)reader.ReadUInt32()); string key = Encoding.UTF8.GetString(reader.ReadBytes(length));
                stream.Position = (stream.Position + 3) & ~3L;
                uint type = reader.ReadUInt32(); int count = checked((int)reader.ReadUInt32());
                Array value = type == 0 ? (Array)new float[count] : type == 1 ? new uint[count] : type == 2 ? new byte[count] : throw new Exception("Unsupported TNPK dtype");
                int size = Buffer.ByteLength(value); byte[] data = reader.ReadBytes(size); if (data.Length != size) throw new Exception("Truncated TNPK record");
                Buffer.BlockCopy(data, 0, value, 0, size); Data.Add(key, value); stream.Position = (stream.Position + 3) & ~3L;
            }
        }
        public static void Write(string file, Dictionary<string, Array> data)
        {
            using var stream = File.Create(file); using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("TNPK")); writer.Write(1u); writer.Write((uint)data.Count);
            foreach (var item in data)
            {
                byte[] key = Encoding.UTF8.GetBytes(item.Key); writer.Write((uint)key.Length); writer.Write(key);
                while (stream.Position % 4 != 0) writer.Write((byte)0);
                writer.Write(item.Value is float[] ? 0u : item.Value is uint[] ? 1u : 2u); writer.Write((uint)item.Value.Length);
                byte[] value = new byte[Buffer.ByteLength(item.Value)]; Buffer.BlockCopy(item.Value, 0, value, 0, value.Length); writer.Write(value);
                while (stream.Position % 4 != 0) writer.Write((byte)0);
            }
        }
    }
    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);
    private static uint[] Fingerprint(byte[] bytes)
    {
        ulong hash = 0xcbf29ce484222325; foreach (byte value in bytes) hash = unchecked((hash ^ value) * 0x100000001b3);
        return new[] { (uint)hash, (uint)(hash >> 32) };
    }
    private static ClothMesh Mesh(Pack p) => new ClothMesh {
        Positions=p.F("m.positions"), RestPositions=p.F("m.rest_pos"), Pinned=p.F("m.pinned"), Faces=p.U("m.faces"),
        FaceDmInverse=p.F("m.face_dm_inv"), FaceArea=p.F("m.face_area"), Hinges=p.U("m.hinges"), HingeWeight=p.F("m.hinge_weight"), Edges=p.U("m.edges"),
        Row=p.U("m.csr_row_ptr"), Neighbors=p.U("m.csr_neighbors"), RestExclusionRadiusSquared=p.F("m.rest_excl_r2")[0],
        Coarse=new CoarseGraph {ClusterId=p.U("m.cluster_id"), InverseSize=p.F("m.cluster_inv_size"), Row=p.U("m.coarse_row_ptr"), Neighbors=p.U("m.coarse_neighbors")},
        Super=new CoarseGraph {ClusterId=p.U("m.super_id"), InverseSize=p.F("m.super_inv_size"), Row=p.U("m.super_row_ptr"), Neighbors=p.U("m.super_neighbors")}
    };
    private static Vector3 Vec(float[] a, int start=0) => new Vector3(a[start], a[start+1], a[start+2]);
    private static SimulationSettings Settings(Pack p)
    {
        var sphere=p.F("p.sphere");
        if(p.U("p.substeps")[0]!=2 || p.U("p.iterations")[0]!=8) throw new Exception("Expected High tier conformance parameters");
        return new SimulationSettings { Gravity=p.F("p.gravity")[0], Damping=p.F("p.damping")[0], Mu=p.F("p.mu")[0], Ka=p.F("p.ka")[0],
            ContactRadius=p.F("p.contact_r")[0], ContactStiffness=p.F("p.contact_k")[0], Friction=p.F("p.friction")[0], QueryRadius=p.F("p.query_radius")[0],
            FloorY=p.F("p.floor_y")[0], Wind=Vec(p.F("p.wind")), WindDrag=p.F("p.wind_drag")[0], WindLift=p.F("p.wind_lift")[0],
            WarpScale=p.F("p.warp_scale")[0], WeftScale=p.F("p.weft_scale")[0], Sphere=new Vector4(sphere[0],sphere[1],sphere[2],sphere[3]),
            SphereVelocity=Vec(p.F("p.sphere_vel")), SdfStiffness=p.F("p.sdf_k")[0], EnableEdgeEdge=p.U("p.ee_enabled")[0]!=0, UsePinTargets=p.Has("t.pin_vel") };
    }
    private static void Motion(GpuCloth g, Pack p, int frame)
    {
        double dt=p.F("p.dt")[0];
        if(p.Has("p.capsules"))
        {
            var rows=p.F("p.capsules"); var capsules=new List<CapsuleInput>(); double t=(frame-1)*dt;
            for(int i=0;i<rows.Length;i+=12)
            {
                Vector3 Move(int offset) => new Vector3((float)(rows[offset]+rows[i+8]*t),(float)(rows[offset+1]+rows[i+9]*t),(float)(rows[offset+2]+rows[i+10]*t));
                capsules.Add(new CapsuleInput(Move(i),Move(i+4),rows[i+3],Vec(rows,i+8)));
            }
            g.SetCapsules(capsules);
        }
        if(p.Has("t.pin_vel"))
        {
            var rest=p.F("m.rest_pos"); var velocity=p.F("t.pin_vel"); var pin=p.F("m.pinned"); var xyz=new float[pin.Length*3];
            for(int i=0;i<pin.Length;i++) for(int k=0;k<3;k++) xyz[3*i+k]=(float)(rest[4*i+k]+velocity[k]*frame*dt);
            g.SetPins(xyz);
        }
    }
    private static readonly BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static Dictionary<string,GraphicsBuffer> Buffers(GpuCloth g) => (Dictionary<string,GraphicsBuffer>)typeof(GpuCloth).GetField("buffers",Private).GetValue(g);
    private static float[] Read(GpuCloth g,string name,int count) { var result=new float[count]; Buffers(g)[name].GetData(result); return result; }
    private static void Stage(GpuCloth g,string stage,int groups)
    {
        var passes=(Dictionary<string,(ComputeShader Shader,int Kernel,PassSpec Spec)>)typeof(GpuCloth).GetField("passes",Private).GetValue(g);
        var pass=passes[stage];var buffers=Buffers(g);
        foreach(var b in pass.Spec.Bindings) {var buffer=buffers[b.BufferName];if(b.Constant)pass.Shader.SetConstantBuffer(b.ShaderName,buffer,0,buffer.count*buffer.stride);else pass.Shader.SetBuffer(pass.Kernel,b.ShaderName,buffer);}
        pass.Shader.Dispatch(pass.Kernel,groups,1,1);
    }
    private static (float[] Update,float[] Log) Forward(GpuCloth g,Pack p,string set,ClothMesh mesh)
    {
        var b=Buffers(g);b["gradBuf"].SetData(p.F(set+".grad_in"));b["lastGradBuf"].SetData(p.F(set+".last_grad"));b["lastUpdateBuf"].SetData(p.F(set+".last_update"));
        var ls=p.F(set+".log_scale_in");b["logScaleBuf"].SetData(new[]{ls[0],ls[1],ls[2],0f,0f,0f,0f,0f});
        int n=(mesh.VertexCount+63)/64,c=(mesh.Coarse.InverseSize.Length+63)/64,s=mesh.Super.InverseSize.Length;
        foreach(string name in new[]{"nedoReduce","nedoEncode","nedoRestrict"})Stage(g,name,n);Stage(g,"nedoCoarse1",c);
        if(s>0){Stage(g,"superClear",(s*32+63)/64);Stage(g,"superRestrict",c);Stage(g,"superHop1",(s+63)/64);Stage(g,"superHop2",(s+63)/64);Stage(g,"superProlong",c);}
        Stage(g,"nedoCoarse2",c);foreach(string name in new[]{"nedoProlong","nedoUpdate","nedoFinish"})Stage(g,name,n);
        return(Read(g,"updateOutBuf",mesh.VertexCount*4),Read(g,"logScaleBuf",8).Skip(4).Take(3).ToArray());
    }
    [Serializable] private sealed class Cost { public string scene,gpu,graphicsApi; public long bufferBytes; public double[] synchronizedStepMs,dispatchCpuMs; }
    public static void Run(string output)
    {
        Directory.CreateDirectory(output);
        foreach(string id in new[]{"cloth_hang","cloth_pin_drag","cloth_capsule"})
        {
            byte[] bytes=Resources.Load<TextAsset>("Conformance/"+id).bytes;var p=new Pack(bytes);var mesh=Mesh(p);var settings=Settings(p);float dt=p.F("p.dt")[0];
            var records=new Dictionary<string,Array>{{"meta.backend",Text("unity")},{"meta.variant",Text("f32")},{"meta.device",Text(SystemInfo.graphicsDeviceName)},
                {"meta.weights",Text("f32")},{"meta.pack_fnv1a64",Fingerprint(bytes)}};
            using(var g=new GpuCloth(mesh))
            {
                var forward=Forward(g,p,"k",mesh);var small=Forward(g,p,"k2",mesh);
                records.Add("fwd.update",forward.Update);records.Add("fwd.log_scale",forward.Log);records.Add("fwd2.update",small.Update);records.Add("fwd2.log_scale",small.Log);
                Motion(g,p,1);typeof(GpuCloth).GetMethod("UploadParameters",Private).Invoke(g,new object[]{dt,ClothQuality.High,settings});
                foreach(string key in new[]{"posCurrBuf","candidateBuf","inertialBuf"})Buffers(g)[key].SetData(p.F("k.pos_perturbed"));
                Stage(g,"vertexGrad",(mesh.VertexCount+63)/64);Stage(g,"elasticGrad",(Math.Max(mesh.Faces.Length/4,mesh.Hinges.Length/4)+63)/64);Stage(g,"gradResolve",(mesh.VertexCount+63)/64);
                records.Add("grad.grad",Read(g,"gradBuf",mesh.VertexCount*4));
            }
            using(var g=new GpuCloth(mesh))
            {
                var checkpoints=p.U("t.checkpoints");var positions=new float[checkpoints.Length*mesh.VertexCount*3];var current=new float[mesh.VertexCount*4];int sample=0;
                var total=new List<double>();var cpu=new List<double>();
                for(int frame=1;frame<=p.U("t.frames")[0];frame++)
                {
                    Motion(g,p,frame);var timer=Stopwatch.StartNew();g.Step(dt,ClothQuality.High,settings);double dispatch=timer.Elapsed.TotalMilliseconds;g.ReadPositions(current);timer.Stop();
                    if(frame>8){cpu.Add(dispatch);total.Add(timer.Elapsed.TotalMilliseconds);}
                    if(sample<checkpoints.Length&&frame==checkpoints[sample]){for(int i=0;i<mesh.VertexCount;i++)Array.Copy(current,i*4,positions,(sample*mesh.VertexCount+i)*3,3);sample++;}
                }
                records.Add("traj.checkpoints",checkpoints);records.Add("traj.pos",positions);
                File.WriteAllText(Path.Combine(output,id+"-cost.json"),JsonUtility.ToJson(new Cost{scene=id,gpu=SystemInfo.graphicsDeviceName,graphicsApi=SystemInfo.graphicsDeviceType.ToString(),
                    bufferBytes=g.BufferBytes,synchronizedStepMs=total.ToArray(),dispatchCpuMs=cpu.ToArray()},true));
            }
            Pack.Write(Path.Combine(output,id+".tnpk"),records);
            UnityEngine.Debug.Log("Completed upstream conformance "+id);
        }
    }
}
