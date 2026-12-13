# Neural Cloth Unity

An **unofficial, experimental** Unity 6.3 URP package based on TinyNeDO v3.
It uses the separately trained 13,384-parameter multigrid network, not the official
NeDO checkpoint. It is not affiliated with NVIDIA, Newton or the researchers.

**Real-device numerical conformance passes: 46/46 upstream checks.** Sample
rendering, no-compute fallback, Off and resource cleanup also pass in the D3D12
validation player. This is an experimental package, not a production recommendation.
No speed advantage is claimed.

![Original CC0 sample cloth](Documentation~/sample.jpg)

The v3 path includes vertex/triangle and edge/edge self-contact and DAT contact
updates. Positions and normals remain on the GPU during normal rendering. Hard
pins follow static or animated meshes, and up to 32 capsule colliders are supported.

## Install

In a Unity 6000.3 URP project, use Package Manager → Install package from git URL:

```text
https://github.com/kblood/NeuralClothUnity.git
```

This follows main; append `#<release-tag>` or `#<commit-sha>` to pin a version.
Import **Cloth and
animated capsules** from the package's Samples tab and open its scene. The sample
uses an original procedural CC0 garment, with no game assets.

For your own mesh, add `NeuralClothComponent` to a readable MeshFilter/MeshRenderer
or SkinnedMeshRenderer. Paint red vertex colors above 0.5 for hard pins; unpainted
meshes pin their top edge by default. Assign capsule colliders. Meshes must be
indexed, nondegenerate triangles in metre units; duplicated UV/seam vertices are
not automatically welded. Skinned meshes use BakeMesh for animated pin targets.

## Quality and limits

| Tier | Behavior |
| --- | --- |
| Off | Original renderer/animation; no cloth simulation |
| Low (default) | Basic bounded CPU edge cloth, up to 2,048 vertices |
| Medium | TinyNeDO v3, 1 substep × 4 iterations |
| High | TinyNeDO v3, 2 substeps × 8 iterations |

The initial GPU backend is **Windows D3D12**, tested on RTX 3080 Ti. Unsupported
compute, missing kernels or GPU initialization failures select the CPU fallback;
above its vertex budget the original renderer is kept. Low is a separate simple
solver, without learned updates or self-contact. A 60 Hz clock processes at most
four steps per update and drops excess backlog. GPU meshes are capped at 16,384
vertices; contact buffers have fixed capacity (no automatic overflow growth).

The renderer is a simple URP cloth material, without production PBR or shadows.
Fractional skin anchors, garment layering policies, seam welding, runtime
blendshape/topology rebuilding and production character integration are not
included. Metal, Vulkan, consoles, mobile and XR are unverified. This package
does not implement liquid, glass fracture, volumetric soft bodies or dents.

**Known TinyNeDO v3 failure:** our separate animated trenchcoat evaluation remained badly
deformed after anchor correction and increased solver work. At the tried settings,
p99 edge stretch was 9.63× (2×8), 5.90× (4×16) or 6.45× (stiffer 2×8), compared with
1.28× for the existing CPU solver. The 4×16 case took about 37 ms GPU in WebGPU.
An additional TinyNeDO run at 5 substeps of 1/300 s and 8 iterations improved p99
stretch to 4.59×, but the front panels still pulled back. It took about 25.2 ms
GPU compute per 60 Hz frame in WebGPU on the shared PC. It remains unsuitable
for that coat at those settings.

A separate offline test of the **official 113,574-parameter checkpoint** on the
same coat/capsule trajectories produced 1.45× p99 stretch at 5×20, versus 1.28×
for the current CPU solver. Its hem still bunched; it penetrated the unpadded
capsules less. The input overlaps two fixed pins, so this is a comparison on
existing game input, not a clean physical validation. Full-body-mesh trials had
two fixed pins about 17 mm inside the body and are **invalid input**, excluded
from any method verdict. Shared-PC CUDA event intervals included CPU enqueue
gaps; an isolated speed comparison was not established. These findings do not
establish a failure of the general NeDO method or fitness for all garments.
The official network is **not included in this package**. No game solver or
game garment is included here.

## Validation and cost

Unity 6000.3.27f1, Windows D3D12, RTX 3080 Ti, Ryzen 7 5700G; shared PC.
The independently recorded upstream `cloth_hang`, `cloth_pin_drag` and
`cloth_capsule` goldens pass all **46 checks** with unchanged upstream tolerances.
They cover hanging cloth, moving pins and a moving capsule. Maximum relative
forward error is 2.31e-5, small-network error 2.63e-5 and gradient error 5.90e-7;
maximum first-frame position error is 0.145 mm. Later scene invariants also pass.
This is numerical conformance, not a pixel match or proof of arbitrary garment quality.
There is no Windows exact-bit fingerprint baseline.

The player also verifies TinyNeDO rendering, Null-device CPU fallback and Off,
each for 180 frames. Disabling restores the original renderer and releases all
solver GPU buffers. The sample uses 1,515,376 bytes of solver buffers. Contact
diagnostics sample the actual drawn capsule mesh at vertices and triangle centres:
in the captured test frame, 0/357 vertices and 0/640 centres are inside, with
minimum clearances 11.69/10.00 mm. Capsule endpoint, radius and velocity input errors
are zero. This single-frame check does not guarantee intersection-free motion.

The initial screenshot misleadingly showed a capsule patch because it was taken
before LateUpdate, pairing current obstacle geometry with the previous cloth
step (10.17 mm vertex / 12.04 mm centre penetration). The validation capture now
runs after the cloth's LateUpdate. No solver tuning, mesh refinement or collider
inflation was used to obtain the corrected image.

High-tier FP32 synchronized steps for the small reference scenes take roughly
29–33 ms in these shared-PC runs, including GPU wait and position readback.
That is **not a GPU timestamp or normal zero-readback frame cost**. Dispatch CPU
cost also varies with contention. Detailed current measurements and gate output
are retained in `Documentation~/Validation`; timings are approximate. Medium has
less work but has not received an independent performance claim.

Engine-free preprocessing/dispatch checks pass **10,380 assertions** against the
exact upstream JavaScript: integer topology exact, float abs 2e-7 + rel 1e-6.
Unity EditMode import/fallback-budget checks pass 2/2; the Null graphics backend
cannot validate actual dispatch, so the real D3D12 player is the numerical gate.
Source, weight, generated shader and sample provenance checks pass 3/3.

## Reproduce

```sh
npm --prefix Tools~ ci --ignore-scripts --no-audit --no-fund
node Tools~/make-reference.mjs
dotnet run --project Tools~/dotnet/NeuralCloth.Checks/NeuralCloth.Checks.csproj -- Tests/Reference/mesh.json
node --test Tools~/provenance.test.mjs
node Tools~/compile-shaders.mjs
node Tools~/make-bindings.mjs
node Tools~/prepare-test-project.mjs
node Tools~/prepare-conformance.mjs
node Tools~/prepare-validation-project.mjs --project=<new-directory-outside-this-repository> --revision=<published-40-character-sha>
```

`TestProject~` holds validation source/templates. Create the actual project outside
the package repository with the last command, then build it using its editor CI
method. The original nested local-file project had missing URP script links even
after a fresh Library; the separate Git-installed project imports and builds
correctly. The precise cause of that project import failure was not isolated.
Run
the player with `--conformance --output <directory>` on a real graphics device.
`Tools~/player-run.mjs` is a private-desktop GPU-queue integration, not required to
consume the package. `Tools~/compare-conformance.mjs` uses upstream's unchanged
comparator and tolerances. The old supplemental browser-reference fixture is not
the acceptance gate.

## Licence and provenance

Apache-2.0; see LICENSE and NOTICE. TinyNeDO code **and included v3 model bytes**
are pinned to `f75915d6b3a58e9aceff3924bcd55795c2e20c84`; no separate model restriction
was found in that source. Official NeDO was audited at
`8124a20d8c7964363c15894e8ec17691702f2ab3`; its checkpoint is not distributed here.
Exact source hashes, changes and retained notices are in `ThirdParty~`.
The build-only Naga translator uses its Apache-2.0 option.

This package contains new code and Apache upstream adaptations, with no code
copied or adapted from GPL CharacterCreator. Apache-2.0 code may be used inside
that GPL-3.0 project; the reverse direction would change the port's licence.
No SMPL/AMASS assets, training datasets, game bodies or game garments are included.
