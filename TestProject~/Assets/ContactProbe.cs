// SPDX-License-Identifier: Apache-2.0
// Independent validation-only distances to the actual drawn convex capsule mesh.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using NeuralCloth.Unity;
public static class ContactProbe
{
    [Serializable] public sealed class Distances
    {
        public int vertexSamples, triangleCentreSamples, verticesInside, centresInside;
        public float minimumVertexSignedDistance, minimumCentreSignedDistance;
        public float solverRadius, expectedRadius, endpointError, radiusError, velocityError;
        public Vector3 solverA,solverB,solverVelocity,expectedVelocity,visibleScale;
    }
    private static Vector3 Closest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
    {
        Vector3 ab=b-a,ac=c-a,ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
        if(d1<=0&&d2<=0)return a;
        Vector3 bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
        if(d3>=0&&d4<=d3)return b;
        float vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
        Vector3 cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
        if(d6>=0&&d5<=d6)return c;
        float vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
        float va=d3*d6-d5*d4;if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
        float inv=1/(va+vb+vc);return a+ab*(vb*inv)+ac*(vc*inv);
    }
    private static float Distance(Vector3 p,Vector3[] vertices,int[] triangles,Vector3 centre)
    {
        float best=float.PositiveInfinity,sign=1;
        for(int i=0;i<triangles.Length;i+=3)
        {
            var a=vertices[triangles[i]];var b=vertices[triangles[i+1]];var c=vertices[triangles[i+2]];
            var normal=Vector3.Cross(b-a,c-a);if(normal.sqrMagnitude<1e-14f)continue;
            if(Vector3.Dot(normal,(a+b+c)/3-centre)<0)normal=-normal;
            var delta=p-Closest(p,a,b,c);float squared=delta.sqrMagnitude;
            if(squared<best){best=squared;sign=Vector3.Dot(delta,normal)<0?-1:1;}
        }
        return sign*Mathf.Sqrt(best);
    }
    public static Distances Measure(NeuralClothComponent simulation,Vector3 previousCentre)
    {
        var type=typeof(NeuralClothComponent);const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var gpu=(GpuCloth)type.GetField("gpu",flags).GetValue(simulation);
        var mesh=simulation.GetComponent<MeshFilter>().sharedMesh;
        var xyzw=new float[mesh.vertexCount*4];gpu.ReadPositions(xyzw);
        var positions=new Vector3[mesh.vertexCount];for(int i=0;i<positions.Length;i++)positions[i]=new Vector3(xyzw[4*i],xyzw[4*i+1],xyzw[4*i+2]);
        var cap=simulation.colliders[0];var visible=cap.GetComponent<MeshFilter>().sharedMesh;
        var surface=visible.vertices;for(int i=0;i<surface.Length;i++)surface[i]=cap.transform.TransformPoint(surface[i]);
        var centre=cap.transform.TransformPoint(cap.center);var scale=cap.transform.lossyScale;
        var input=((List<CapsuleInput>)type.GetField("capsules",flags).GetValue(simulation))[0];
        float radius=cap.radius*Math.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.z));
        float half=Math.Max(0,cap.height*Mathf.Abs(scale.y)/2-radius);var axis=cap.transform.up;
        var expectedVelocity=(centre-previousCentre)/Math.Max(Time.deltaTime,1e-6f);
        var result=new Distances {vertexSamples=positions.Length,triangleCentreSamples=mesh.triangles.Length/3,
            minimumVertexSignedDistance=float.PositiveInfinity,minimumCentreSignedDistance=float.PositiveInfinity,
            solverRadius=input.Radius,expectedRadius=radius,solverA=input.A,solverB=input.B,solverVelocity=input.Velocity,
            expectedVelocity=expectedVelocity,visibleScale=scale,endpointError=Math.Max(Vector3.Distance(input.A,centre-axis*half),Vector3.Distance(input.B,centre+axis*half)),
            radiusError=Mathf.Abs(input.Radius-radius),velocityError=Vector3.Distance(input.Velocity,expectedVelocity)};
        var faces=visible.triangles;
        foreach(var p in positions){float d=Distance(p,surface,faces,centre);result.minimumVertexSignedDistance=Math.Min(result.minimumVertexSignedDistance,d);if(d < -1e-5f)result.verticesInside++;}
        var indices=mesh.triangles;
        for(int i=0;i<indices.Length;i+=3){float d=Distance((positions[indices[i]]+positions[indices[i+1]]+positions[indices[i+2]])/3,surface,faces,centre);result.minimumCentreSignedDistance=Math.Min(result.minimumCentreSignedDistance,d);if(d < -1e-5f)result.centresInside++;}
        return result;
    }
}
