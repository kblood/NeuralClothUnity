# Neural Cloth Unity

An **unofficial** Unity package based on TinyNeDO v3, the separately trained
13,384-parameter multigrid variant of the NeDO research. It is not the official
NeDO checkpoint converted to Unity and is not affiliated with NVIDIA or Newton.

**Work in progress: not yet a usable or verified GPU release.** Engine-free mesh
preprocessing and the complete v3/VT/EE/DAT dispatch plan pass **10,380 assertions**
against the exact upstream JavaScript reference: integer topology and dispatch
match exactly; float arrays use absolute 2e-7 + relative 1e-6 tolerance. All 43
upstream compute entry points translate to HLSL. The v3 GPU binding/component and
basic CPU fallback compile against Unity 6.3 reference assemblies. Actual Unity
player compiles all43 upstream compute entry points plus the normal builder.
The independent Windows player build passes (Unity6000.3.27f1, DX12 target).
Real-device dispatch, upstream golden conformance and timing validation are still
pending. No performance advantage is claimed. The real-trenchcoat
comparison remains in the separate CharacterCreator evaluation.

The intended deliverable is an Apache-2.0 UPM package with v3 self-contact,
switchable quality and fallback, an original CC0 sample, pinned upstream notices,
and measured Unity/browser parity and timings. It will live in its own public
repository under the kblood account when an empty repository is available.

This package contains no code adapted from the GPL CharacterCreator project.
Apache-2.0 upstream code can be used inside that GPL-3.0 project; copying GPL
runtime code into this Apache-2.0 package would require a different licence.

Source provenance and changes are listed in NOTICE and `ThirdParty~/upstream.json`.

CPU checks (no Unity editor or GPU):

```sh
node Tools~/make-reference.mjs
dotnet run --project Tools~/dotnet/NeuralCloth.Checks/NeuralCloth.Checks.csproj -- Tests/Reference/mesh.json
```

Rebuild HLSL with the pinned, build-only translator:

```sh
npm --prefix Tools~ ci --ignore-scripts --no-audit --no-fund
node Tools~/compile-shaders.mjs
```

The shaders now also compile in Unity's standalone player build. This still does
not prove correct GPU execution. The initial headless EditMode test's HasKernel
check returned false on Unity's Null backend; the test now validates imported
assets/entry declarations there and reserves actual kernel checks for the player.

Release acceptance must include upstream's recorded `cloth_hang`,
`cloth_pin_drag` and `cloth_capsule` conformance goldens/tolerances. A comparison
only against our own browser run could repeat a shared fault. The supplemental
120-frame browser/Unity input check declares absolute2mm + relative1e-4 position
tolerance in advance; it cannot replace upstream's stricter kernel/first-frame
and scene-specific invariant gates.

The coat verdict is suspended while those independent controls are tested. The
first FP16/subgroup coat run looked badly deformed and was slower, but the
adapter omitted partial-pin distance constraints. The raw upstream demo's scene
builder also returns zero-filled hinge/weight/edge arrays. Neither observation
is grounds to claim that the NeDO method cannot work. This package's indexed
mesh preprocessing follows the separate, populated upstream mesh builder.
