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
shader import, GPU parity and timing validation are still pending. No performance advantage is claimed. The real-trenchcoat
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

This compiles WGSL into HLSL; it does not prove that Unity accepts the shader or
that the resulting simulation matches the browser. Those gates remain pending.
