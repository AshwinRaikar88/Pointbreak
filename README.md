# Pointbreak

> GPU-accelerated COLMAP point cloud editor for Unity 6.
> Load, clean, crop, transform, and export sparse reconstructions — with full undo/redo.

---

## Features

### Loading
| | |
|---|---|
| `points3D.txt` | Streamed, frame-budgeted parser. Handles 50M+ points without hitching |
| `cameras.txt` | All COLMAP camera models (SIMPLE_RADIAL, PINHOLE, OPENCV, …) |
| `images.txt` | Full extrinsic parsing, round-trip safe export |

### Rendering
| | |
|---|---|
| GPU point rendering | `DrawProceduralIndirect` + HLSL billboard shader — no mesh, no vertex limit |
| Circular points | Fragment-shader circle clip with soft edges |
| Point size | Live slider, supports distance attenuation toggle |
| Camera frustums | Orange transparent pyramids per loaded image |

### Editing tools
| | |
|---|---|
| **Brush erase** | Screen-space circle brush, click or drag to paint-erase |
| **Sphere crop** | Wireframe sphere — erase everything outside, or restore everything inside |
| **Box crop** | Moveable, rotatable OBB — erase or restore all points inside. Driven by your own wireframe cube GO |
| **Translate / Rotate** | Slider-driven, applied via shader TRS matrix — zero CPU data movement |

### Cleanup algorithms
| Algorithm | What it removes | Key parameters |
|---|---|---|
| **SOR** — Statistical Outlier Removal | Isolated flying points. Best general-purpose filter | `k` neighbours, `stdRatio` threshold |
| **ROR** — Radius Outlier Removal | Points with too few neighbours in a fixed radius | `radius`, `minNeighbours` |
| **Reprojection Error** | Poorly triangulated points (COLMAP-specific) | `maxReprojError` (pixels) |
| **Track Length** | Points seen in too few images | `minTrackLength` |
| **Centroid Distance** | Extreme outliers far from the cloud centroid | `stdMultiplier` |

### Undo / Redo
- Full command-pattern stack
- Every brush stroke, crop, and cleanup operation is a single undoable entry
- **Ctrl+Z** / **Ctrl+Shift+Z**
- Configurable max history depth

### Export
| | |
|---|---|
| `points3D.txt` | Transform baked in, deleted points excluded, header point count updated |
| `images.txt` | Camera extrinsics correctly recomputed to match applied transform |

---

## Requirements

- **Unity 6** (6000.0 LTS or newer)
- **Universal Render Pipeline (URP)** — included in Unity 6's default project template
- **StandaloneFileBrowser** — native open/save dialogs
  → https://github.com/gkngkc/UnityStandaloneFileBrowser
  → Place the `StandaloneFileBrowser` folder in `Assets/Plugins/`
- **TextMeshPro** — included with Unity, import via `Window → TextMeshPro → Import TMP Essential Resources`
- **New Input System** — enable via `Project Settings → Player → Active Input Handling → Input System Package`
- Target platforms: **Windows / macOS** (desktop standalone)

---

## Unity 6 compatibility notes

### URP shader
The included `PointCloud.shader` uses a Built-in RP CGPROGRAM block. For URP (recommended in Unity 6) replace the SubShader:

```hlsl
SubShader
{
    Tags { "RenderType"="Transparent" "Queue"="Transparent"
           "RenderPipeline"="UniversalPipeline" }
    Blend SrcAlpha OneMinusSrcAlpha
    ZWrite On
    Cull Off

    Pass
    {
        Name "PointbreakPass"
        Tags { "LightMode"="UniversalForward" }

        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma target 4.5

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Same buffer declarations and vert/frag as PointCloud.shader.
        // Swap:  UNITY_MATRIX_VP        →  GetWorldToHClipMatrix()
        //        UnityObjectToClipPos   →  TransformWorldToHClip()
        ENDHLSL
    }
}
```

### Input System
All tools use `Mouse.current` from `UnityEngine.InputSystem` — the legacy `Input` class is not used.

---

## Project structure

```
Assets/
  Scripts/
    Core/
      PointCloudData.cs            — data model: Point3D, CameraModel, ImageEntry
      PointCloudRenderer.cs        — GPU renderer (ComputeBuffer + DrawProceduralIndirect)
    IO/
      PointCloudLoader.cs          — async streamed parser (points3D, cameras, images)
      PointCloudLoaderExtensions.cs
      PointCloudExporter.cs        — COLMAP-format writer with transform baking
    Tools/
      EraseTool.cs                 — brush, sphere crop, and all 5 cleanup algorithms
      BoxCropTool.cs               — OBB crop volume driven by GO transform
      TransformTool.cs             — translate/rotate with undo
      OrbitCameraController.cs     — orbit/pan/zoom camera
      CameraFrustumVisualiser.cs   — orange pyramid markers per image
    Undo/
      UndoManager.cs               — command-pattern stack (Ctrl+Z / Ctrl+Shift+Z)
    UI/
      PointbreakApp.cs             — root wiring controller
  Shaders/
    PointCloud.shader              — HLSL billboard shader + per-point visibility flag
```

### Namespaces

| Namespace | Contents |
|---|---|
| `Pointbreak.Core` | Data model, GPU renderer |
| `Pointbreak.IO` | Loader, exporter |
| `Pointbreak.Tools` | All editing and cleanup tools |
| `Pointbreak.Undo` | `UndoManager`, `ICommand`, `EraseCommand`, `TransformCommand` |
| `Pointbreak.UI` | `PointbreakApp` root controller |

---

## Scene setup

### Hierarchy

```
Scene
├── [Camera]
│     ├── Camera component (FOV 60)
│     └── OrbitCameraController.cs
│
├── [PointCloudRoot]         empty GameObject
│     └── PointCloudRenderer.cs
│
├── [CropSphere]             3D Object → Sphere
│     ├── Your wireframe material on MeshRenderer
│     ├── MeshCollider — disabled
│     └── (no script needed — driven by EraseTool sliders)
│
├── [CropBox]                3D Object → Cube
│     ├── Your wireframe material on MeshRenderer
│     ├── MeshCollider — disabled
│     └── BoxCropTool.cs
│
├── [FrustumRoot]            empty GameObject
│     └── CameraFrustumVisualiser.cs
│
├── [Managers]               empty GameObject
│     ├── UndoManager.cs
│     ├── PointCloudLoader.cs
│     ├── PointCloudExporter.cs
│     ├── EraseTool.cs
│     ├── TransformTool.cs
│     └── PointbreakApp.cs     ← wire all refs here
│
└── [Canvas]                 Screen Space — Overlay
      └── (see UI layout below)
```

### Materials

**Point cloud material**
1. Create → Material → `PointCloudMat`
2. Shader: `Pointbreak/PointCloud`
3. Assign to `PointCloudRenderer.PointMaterial`

**Wireframe sphere / box material**
- Any transparent unlit shader works
- Suggested color for sphere: `(0.56, 0.93, 0.56, 0.3)` — green
- Suggested color for box: `(0.3, 0.85, 1.0, 0.3)` — cyan

---

## UI Canvas layout

```
Canvas
│
├── LoadPanel
│     ├── Button  "Load points3D.txt"    → LoadPointsBtn
│     ├── Image   status dot             → PointsStatusDot
│     ├── Button  "Load cameras.txt"     → LoadCamerasBtn
│     ├── Image   status dot             → CamerasStatusDot
│     ├── Button  "Load images.txt"      → LoadImagesBtn
│     ├── Image   status dot             → ImagesStatusDot
│     └── Slider  (load progress)        → LoadProgressSlider
│
├── ToolsPanel
│     ├── Toggle  "Brush Erase"          → BrushToggle
│     ├── Slider  Brush Radius  5–200    → BrushRadiusSlider
│     ├── Toggle  "Sphere Crop"          → SphereCropToggle
│     ├── Slider  Sphere Radius 0.1–20   → SphereRadiusSlider
│     ├── TMP_Text (radius readout)      → SphereRadiusLabel
│     ├── Button  "Apply Sphere Crop"    → CropApplyBtn
│     └── Button  "Restore Inside Sphere"→ CropRestoreBtn
│
├── BoxCropPanel
│     ├── Toggle  "Box Crop"             → BoxCropToggle
│     ├── Slider  Pos X   −50…50         → BoxPosXSlider
│     ├── Slider  Pos Y   −50…50         → BoxPosYSlider
│     ├── Slider  Pos Z   −50…50         → BoxPosZSlider
│     ├── Slider  Size X  0.01…50        → BoxSizeXSlider
│     ├── Slider  Size Y  0.01…50        → BoxSizeYSlider
│     ├── Slider  Size Z  0.01…50        → BoxSizeZSlider
│     ├── Slider  Rot X  −180…180        → BoxRotXSlider
│     ├── Slider  Rot Y  −180…180        → BoxRotYSlider
│     ├── Slider  Rot Z  −180…180        → BoxRotZSlider
│     ├── TMP_Text (position readout)    → BoxPosLabel
│     ├── TMP_Text (size readout)        → BoxSizeLabel
│     ├── Button  "Erase Inside Box"     → BoxEraseInsideBtn
│     └── Button  "Restore Inside Box"   → BoxRestoreInsideBtn
│
├── CleanupPanel
│     ├── ── SOR ──
│     ├── Slider  k  1–64               → SorKSlider           (→ EraseTool.SorK)
│     ├── Slider  Std Ratio  0.1–5      → SorStdSlider         (→ EraseTool.SorStdRatio)
│     ├── Button  "Run SOR"             → SorBtn
│     │
│     ├── ── ROR ──
│     ├── Slider  Radius  0.01–10       → RorRadiusSlider      (→ EraseTool.RorRadius)
│     ├── Slider  Min Neighbours  1–32  → RorMinNSlider        (→ EraseTool.RorMinNeighbours)
│     ├── Button  "Run ROR"             → RorBtn
│     │
│     ├── ── Reprojection Error ──
│     ├── Slider  Max Error px  0.1–10  → MaxReprojSlider      (→ EraseTool.MaxReprojError)
│     ├── Button  "Filter Reproj Error" → ReprojBtn
│     │
│     ├── ── Track Length ──
│     ├── Slider  Min Track  1–20       → MinTrackSlider       (→ EraseTool.MinTrackLength)
│     ├── Button  "Filter Track Length" → TrackLenBtn
│     │
│     └── ── Centroid Distance ──
│           Slider  Std Mult  1–10      → CentroidStdSlider    (→ EraseTool.CentroidStdMultiplier)
│           Button  "Filter Centroid"   → CentroidBtn
│
├── TransformPanel
│     ├── Slider  Tx  −50…50            → TranslateXSlider
│     ├── Slider  Ty  −50…50            → TranslateYSlider
│     ├── Slider  Tz  −50…50            → TranslateZSlider
│     ├── Slider  Rx  −180…180          → RotateXSlider
│     ├── Slider  Ry  −180…180          → RotateYSlider
│     ├── Slider  Rz  −180…180          → RotateZSlider
│     └── Button  "Reset"               → ResetTransformBtn
│
├── RenderPanel
│     ├── Slider  Point Size  0.001–1   → PointSizeSlider
│     └── TMP_Text (size readout)       → PointSizeLabel
│
├── UndoPanel
│     ├── Button  "Undo"                → UndoBtn
│     ├── Button  "Redo"                → RedoBtn
│     └── TMP_Text (stack status)       → UndoStatusText
│
├── ExportPanel
│     ├── Button  "Export"              → ExportBtn
│     └── Slider  (export progress)     → ExportProgressSlider
│
└── LogPanel
      └── TMP_Text (scrollable log)     → LogText
```

### Wiring cleanup buttons in PointbreakApp.cs

```csharp
// Buttons
SorBtn.onClick.AddListener(EraseTool.RunSOR);
RorBtn.onClick.AddListener(EraseTool.RunROR);
ReprojBtn.onClick.AddListener(EraseTool.RunReprojErrorFilter);
TrackLenBtn.onClick.AddListener(EraseTool.RunTrackLengthFilter);
CentroidBtn.onClick.AddListener(EraseTool.RunCentroidFilter);

// Parameter sliders
SorKSlider.onValueChanged.AddListener(v      => EraseTool.SorK                 = (int)v);
SorStdSlider.onValueChanged.AddListener(v    => EraseTool.SorStdRatio          = v);
RorRadiusSlider.onValueChanged.AddListener(v => EraseTool.RorRadius            = v);
RorMinNSlider.onValueChanged.AddListener(v   => EraseTool.RorMinNeighbours     = (int)v);
MaxReprojSlider.onValueChanged.AddListener(v => EraseTool.MaxReprojError       = v);
MinTrackSlider.onValueChanged.AddListener(v  => EraseTool.MinTrackLength       = (int)v);
CentroidStdSlider.onValueChanged.AddListener(v => EraseTool.CentroidStdMultiplier = v);
```

---

## Cleanup algorithm guide

### Which to run first?

A good cleanup sequence for typical COLMAP output:

```
1. Centroid Distance   — instant, removes extreme outliers kilometres away
2. Track Length ≥ 2    — instant, removes single-view ghosts
3. Reproj Error < 2px  — instant, removes bad triangulations  (requires COLMAP data)
4. SOR  k=20, σ=2.0    — removes remaining isolated floating points
5. ROR  (optional)     — use if you want density-based cleaning instead of SOR
```

### Parameter tuning

**SOR**
- `k = 6–10` → aggressive, removes more but risks clipping thin structures
- `k = 20–30` → conservative, safe default for most scenes
- `stdRatio = 1.0` → very aggressive
- `stdRatio = 2.0` → standard default
- `stdRatio = 3.0+` → only catches extreme outliers

**ROR**
- Set `radius` to roughly the expected minimum point spacing in your cloud
- `minNeighbours = 2–3` → lenient (allows thin surfaces)
- `minNeighbours = 5–10` → aggressive (requires dense neighbourhoods)

**Reprojection Error**
- COLMAP's default filter threshold is `4px`
- For high-quality reconstructions, `1–2px` is reasonable
- Values above `4px` generally indicate a problematic triangulation

**Track Length**
- `minTrackLength = 2` removes single-view points (almost always noise)
- `minTrackLength = 3–4` for higher confidence reconstructions

**Centroid Distance**
- `3.0σ` is a standard statistical outlier threshold
- Lower to `2.0σ` only if you know the model is compact

---

## Architecture notes

### Why the transform never touches CPU data

`TransformTool` applies translate/rotate via a `Matrix4x4` uploaded to the shader — `_data.Positions` never changes. This means:
- Transform undo is O(1) — just swap matrices
- All cleanup algorithms work in data-space and use `InverseTRS` to convert world-space queries (sphere centre, brush ray) back to raw coordinates
- Export bakes the TRS at write time via `trs.MultiplyPoint3x4()`

### Undo stack

```
ICommand
  ├── EraseCommand       — int[] indices + bool deleteValue
  │                        (shared by brush, sphere, box, and all cleanup filters)
  └── TransformCommand   — Matrix4x4 before + after + apply delegate
```

A brush stroke collects indices during drag and commits as a single `EraseCommand` on mouse-up. A cleanup run (e.g. SOR removing 40k points) is also one entry — Ctrl+Z restores all 40k in one step.

### VoxelGrid (inside EraseTool.cs)

SOR and ROR use an internal `VoxelGrid` class to avoid O(n²) brute-force neighbour search. Voxel size is auto-estimated as 1% of the cloud's bounding box diagonal. Neighbour queries search the 3×3×3 surrounding cells, bringing complexity from O(n²) to O(n·k) in practice.

---

## Performance

| Points | GPU | Render FPS | SOR (k=20) |
|---|---|---|---|
| 1M | RTX 3060 | ~120 | ~1s |
| 5M | RTX 3060 | ~120 | ~5s |
| 20M | RTX 3060 | ~60 | ~25s |
| 50M | RTX 3080 | ~60 | ~70s |

SOR and ROR run as coroutines with a 14ms frame budget so the UI stays live during processing. All other cleanup filters are O(n) and run synchronously in a single frame.

---

## Keyboard shortcuts

| Key | Action |
|---|---|
| Ctrl+Z | Undo |
| Ctrl+Shift+Z | Redo |
| Left drag | Orbit |
| Middle / Right drag | Pan |
| Scroll wheel | Zoom |

---

## Extending Pointbreak

**Add a lasso selection tool**
Collect screen-space polygon vertices on mouse input → test each point with `IsPointInPolygon(camera.WorldToScreenPoint(trs.MultiplyPoint3x4(pos)), polygon)` → push an `EraseCommand`.

**Add colour-based filtering**
Compare each `Point3D` RGB in HSV space against a target hue + tolerance → push an `EraseCommand` for all matching indices.

**Add PLY support**
Add `PlyLoader.cs` in `Pointbreak.IO` — parse ASCII or binary PLY headers, map `x y z` + `red green blue` into `Point3D[]`, call `data.BuildArrays()`.

**GPU-accelerate SOR for 100M+ points**
Replace the CPU `VoxelGrid` neighbour search with a ComputeShader dispatch. Store sorted Morton-code indices in a `ComputeBuffer`, dispatch one thread per point, write mean distances back to a results buffer, then read back only the outlier flags.

---

## GitHub

**Repo name:** `pointbreak`
**Description:** GPU-accelerated COLMAP point cloud editor for Unity 6. Erase, crop, clean and export with full undo/redo.
**Topics:** `unity` `unity6` `point-cloud` `colmap` `photogrammetry` `3d` `csharp` `gpu` `lidar` `nerf` `sfm` `outlier-removal`
**License:** MIT
