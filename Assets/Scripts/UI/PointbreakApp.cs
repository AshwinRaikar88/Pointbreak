using System.IO;
using UnityEngine;
using UnityEngine.UI;
using SFB;   // StandaloneFileBrowser (free Unity Asset Store package)
using Pointbreak.Core;
using Pointbreak.IO;
using Pointbreak.Tools;
using Pointbreak.Undo;
using TMPro;

namespace Pointbreak.UI
{
    /// <summary>
    /// Root controller.  Wires the UI panels to the core systems.
    ///
    /// Scene setup (in Inspector):
    ///   • Main Camera          → has OrbitCameraController
    ///   • PointCloudRoot       → empty GO with PointCloudRenderer
    ///   • UndoManagerGO        → UndoManager component
    ///   • CropSphere           → sphere with wireframe material
    ///   • FrustumRoot          → CameraFrustumVisualiser
    ///   • Canvas               → all UI elements
    ///
    /// Dependencies (free assets / built-in):
    ///   StandaloneFileBrowser  github.com/gkngkc/UnityStandaloneFileBrowser
    /// </summary>
    public class PointbreakApp : MonoBehaviour
    {
        // ---- scene references -----------------------------------------------
        [Header("Core")]
        public PointCloudRenderer    Renderer;
        public PointCloudLoader      Loader;
        public PointCloudExporter    Exporter;
        public OrbitCameraController OrbitCamera;
        public CameraFrustumVisualiser FrustumVis;

        [Header("Tools")]
        public EraseTool     EraseTool;
        public TransformTool TransformTool;
        public Transform     CropSphereTransform;
        public BoxCropTool   BoxCropTool;

        // ---- UI panels -------------------------------------------------------
        [Header("UI — Load Panel")]
        public Button  LoadPointsBtn;
        public Button  LoadCamerasBtn;
        public Button  LoadImagesBtn;
        public Image   PointsStatusDot;
        public Image   CamerasStatusDot;
        public Image   ImagesStatusDot;
        public Slider  LoadProgressSlider;

        [Header("UI — Tools Panel")]
        public Toggle  BrushToggle;
        public Toggle  SphereCropToggle;
        public Slider  BrushRadiusSlider;
        public Slider  SphereRadiusSlider;
        public TMP_Text    SphereRadiusLabel;
        public Button  CropApplyBtn;
        public Button  CropRestoreBtn;

        [Header("UI — Box Crop Panel")]
        public Toggle  BoxCropToggle;
        // Position sliders
        public Slider  BoxPosXSlider;
        public Slider  BoxPosYSlider;
        public Slider  BoxPosZSlider;
        // Size sliders
        public Slider  BoxSizeXSlider;
        public Slider  BoxSizeYSlider;
        public Slider  BoxSizeZSlider;
        // Rotation sliders
        public Slider  BoxRotXSlider;
        public Slider  BoxRotYSlider;
        public Slider  BoxRotZSlider;
        // Action buttons
        public Button  BoxEraseInsideBtn;
        public Button  BoxRestoreInsideBtn;
        // Live readout labels (optional but handy)
        public TMP_Text    BoxSizeLabel;
        public TMP_Text    BoxPosLabel;

        [Header("UI — Transform Panel")]
        public Slider  TranslateXSlider;
        public Slider  TranslateYSlider;
        public Slider  TranslateZSlider;
        public Slider  RotateXSlider;
        public Slider  RotateYSlider;
        public Slider  RotateZSlider;
        public Button  ResetTransformBtn;

        [Header("UI — Undo Panel")]
        public Button  UndoBtn;
        public Button  RedoBtn;
        public TMP_Text    UndoStatusText;

        [Header("UI — Export Panel")]
        public Button  ExportBtn;
        public Slider  ExportProgressSlider;

        [Header("UI — Log")]
        public TMP_Text    LogText;

        [Header("Status colours")]
        public Color ColorOk      = new Color(0.56f, 0.93f, 0.56f);
        public Color ColorPending = new Color(1f, 0.84f, 0.5f);
        public Color ColorIdle    = new Color(0.7f, 0.7f, 0.7f);

        // ---- state ----------------------------------------------------------
        private PointCloudData _data;
        private bool _camerasLoaded, _imagesLoaded;

        // Translation accumulator (so sliders are incremental)
        private Vector3 _lastTranslation;
        private Vector3 _lastRotation;

        // ---- lifecycle ------------------------------------------------------
        private void Awake()
        {
            _data = new PointCloudData();
            EraseTool.Bind(_data);
            EraseTool.CropSphereTransform = CropSphereTransform;
        }

        private void Start()
        {
            // Load
            LoadPointsBtn.onClick.AddListener(OnLoadPoints);
            LoadCamerasBtn.onClick.AddListener(OnLoadCameras);
            LoadImagesBtn.onClick.AddListener(OnLoadImages);

            // Loader events
            Loader.OnProgress.AddListener(p => LoadProgressSlider.value = p);
            Loader.OnLoaded.AddListener(OnPointsLoaded);
            Loader.OnError.AddListener(msg => Log($"[Error] {msg}"));

            // Tools
            BrushToggle.onValueChanged.AddListener(v =>
            {
                EraseTool.Mode = v ? EraseMode.Brush : EraseMode.None;
                // OrbitCamera.Enabled = !v;
            });
            SphereCropToggle.onValueChanged.AddListener(v =>
            {
                CropSphereTransform.gameObject.SetActive(v);
                if (v && BrushToggle.isOn) BrushToggle.isOn = false;
            });

            BrushRadiusSlider.onValueChanged.AddListener(v => EraseTool.BrushRadius = v);

            SphereRadiusSlider.onValueChanged.AddListener(v =>
            {
                float r = v * 0.5f;
                EraseTool.CropSphereRadius = r;
                CropSphereTransform.localScale = Vector3.one * r * 2f;
                SphereRadiusLabel.text = r.ToString("F2");
            });

            CropApplyBtn.onClick.AddListener(EraseTool.ApplySphereCrop);
            CropRestoreBtn.onClick.AddListener(EraseTool.RestoreInsideSphere);

            // Box crop toggle
            if (BoxCropToggle != null)
                BoxCropToggle.onValueChanged.AddListener(v =>
                {
                    if (BoxCropTool != null) BoxCropTool.enabled = v;
                    if (v && BrushToggle.isOn) BrushToggle.isOn = false;
                    UpdateBoxLabels();
                });

            // Box position sliders
            if (BoxPosXSlider != null) BoxPosXSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetPositionX(v); UpdateBoxLabels(); });
            if (BoxPosYSlider != null) BoxPosYSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetPositionY(v); UpdateBoxLabels(); });
            if (BoxPosZSlider != null) BoxPosZSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetPositionZ(v); UpdateBoxLabels(); });

            // Box size sliders
            if (BoxSizeXSlider != null) BoxSizeXSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetSizeX(v); UpdateBoxLabels(); });
            if (BoxSizeYSlider != null) BoxSizeYSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetSizeY(v); UpdateBoxLabels(); });
            if (BoxSizeZSlider != null) BoxSizeZSlider.onValueChanged.AddListener(v => { BoxCropTool?.SetSizeZ(v); UpdateBoxLabels(); });

            // Box rotation sliders
            if (BoxRotXSlider != null) BoxRotXSlider.onValueChanged.AddListener(v => BoxCropTool?.SetRotationX(v));
            if (BoxRotYSlider != null) BoxRotYSlider.onValueChanged.AddListener(v => BoxCropTool?.SetRotationY(v));
            if (BoxRotZSlider != null) BoxRotZSlider.onValueChanged.AddListener(v => BoxCropTool?.SetRotationZ(v));

            // Box action buttons
            if (BoxEraseInsideBtn != null)
                BoxEraseInsideBtn.onClick.AddListener(() =>
                {
                    if (BoxCropTool == null || !_data.IsLoaded) return;
                    int before = _data.LiveCount;
                    BoxCropTool.EraseInsideBox(_data, Renderer);
                    int erased = before - _data.LiveCount;
                    Log($"Box erase: removed {erased:N0} points.");
                });

            if (BoxRestoreInsideBtn != null)
                BoxRestoreInsideBtn.onClick.AddListener(() =>
                {
                    if (BoxCropTool == null || !_data.IsLoaded) return;
                    BoxCropTool.RestoreInsideBox(_data, Renderer);
                    Log("Box restore complete.");
                });

            // Transform sliders — preview on change, commit on pointer-up
            RegisterTransformSlider(TranslateXSlider, _ => PreviewTranslation(), CommitTranslation);
            RegisterTransformSlider(TranslateYSlider, _ => PreviewTranslation(), CommitTranslation);
            RegisterTransformSlider(TranslateZSlider, _ => PreviewTranslation(), CommitTranslation);
            RegisterTransformSlider(RotateXSlider,    _ => PreviewRotation(),    CommitRotation);
            RegisterTransformSlider(RotateYSlider,    _ => PreviewRotation(),    CommitRotation);
            RegisterTransformSlider(RotateZSlider,    _ => PreviewRotation(),    CommitRotation);

            ResetTransformBtn.onClick.AddListener(() =>
            {
                TransformTool.ResetTransform();
                ResetTransformSliders();
            });

            // Undo / Redo
            UndoBtn.onClick.AddListener(UndoManager.Instance.UndoLast);
            RedoBtn.onClick.AddListener(UndoManager.Instance.RedoLast);
            UndoManager.Instance.OnStackChanged.AddListener(s =>
            {
                UndoStatusText.text = s;
                UndoBtn.interactable = UndoManager.Instance.CanUndo;
                RedoBtn.interactable = UndoManager.Instance.CanRedo;
            });

            // Export
            ExportBtn.onClick.AddListener(OnExport);
            Exporter.OnProgress.AddListener(p => ExportProgressSlider.value = p);
            Exporter.OnDone.AddListener(p => Log($"Exported: {p}"));
            Exporter.OnError.AddListener(msg => Log($"[Export error] {msg}"));

            RefreshStatusDots();
        }

        // ---- load handlers --------------------------------------------------
        private void OnLoadPoints()
        {
            var paths = StandaloneFileBrowser.OpenFilePanel("Open points3D.txt", "", "txt", false);
            if (paths.Length == 0) return;
            Log("Loading points...");
            Loader.LoadPoints3D(paths[0]);
        }

        private void OnLoadCameras()
        {
            var paths = StandaloneFileBrowser.OpenFilePanel("Open cameras.txt", "", "txt", false);
            if (paths.Length == 0) return;
            Log("Loading cameras...");
            // Cameras are loaded into the existing _data object
            StartCoroutine(LoadCamerasCoroutine(paths[0]));
        }

        private System.Collections.IEnumerator LoadCamerasCoroutine(string path)
        {
            var inner = Loader.GetComponent<PointCloudLoader>();
            // Use reflection-free approach: load via Loader's coroutine via a helper
            // (In a full project: expose a LoadCamerasInto(path, data) method on Loader)
            yield return StartCoroutine(Loader.LoadCamerasInto(path, _data));
            _camerasLoaded = true;
            RefreshStatusDots();
            Log($"Cameras loaded ({_data.Cameras.Count})");
            if (_data.IsLoaded) FrustumVis?.Build(_data);
        }

        private void OnLoadImages()
        {
            var paths = StandaloneFileBrowser.OpenFilePanel("Open images.txt", "", "txt", false);
            if (paths.Length == 0) return;
            Log("Loading images...");
            Loader.LoadImages(paths[0], _data);
            _imagesLoaded = true;
            RefreshStatusDots();
        }

        private void OnPointsLoaded(PointCloudData loaded)
        {
            _data = loaded;
            EraseTool.Bind(_data);

            Renderer.Upload(_data);
            OrbitCamera.FrameBounds(_data.ComputeBounds());
            TransformTool.SetPivot(_data.ComputeBounds().center);

            UndoManager.Instance.Clear();
            RefreshStatusDots();
            Log($"Loaded {_data.Points.Count:N0} points.");
        }

        // ---- transform ------------------------------------------------------
        private void PreviewTranslation()
        {
            var delta = new Vector3(
                TranslateXSlider.value - _lastTranslation.x,
                TranslateYSlider.value - _lastTranslation.y,
                TranslateZSlider.value - _lastTranslation.z
            );
            TransformTool.PreviewTranslation(new Vector3(
                TranslateXSlider.value,
                TranslateYSlider.value,
                TranslateZSlider.value
            ));
        }

        private void CommitTranslation()
        {
            _lastTranslation = new Vector3(TranslateXSlider.value, TranslateYSlider.value, TranslateZSlider.value);
            TransformTool.CommitTransform("Translate");
        }

        private void PreviewRotation()
        {
            TransformTool.PreviewRotation(new Vector3(
                RotateXSlider.value, RotateYSlider.value, RotateZSlider.value
            ));
        }

        private void CommitRotation()
        {
            _lastRotation = new Vector3(RotateXSlider.value, RotateYSlider.value, RotateZSlider.value);
            TransformTool.CommitTransform("Rotate");
        }

        private void ResetTransformSliders()
        {
            TranslateXSlider.SetValueWithoutNotify(0);
            TranslateYSlider.SetValueWithoutNotify(0);
            TranslateZSlider.SetValueWithoutNotify(0);
            RotateXSlider.SetValueWithoutNotify(0);
            RotateYSlider.SetValueWithoutNotify(0);
            RotateZSlider.SetValueWithoutNotify(0);
            _lastTranslation = Vector3.zero;
            _lastRotation    = Vector3.zero;
        }

        // ---- export ---------------------------------------------------------
        private void OnExport()
        {
            if (!_data.IsLoaded) { Log("No data loaded."); return; }

            var folder = StandaloneFileBrowser.SaveFilePanel("Export points3D.txt",
                "", "modifiedPoints3D", "txt");
            if (string.IsNullOrEmpty(folder)) return;

            Exporter.ExportPoints3D(_data, TransformTool.CurrentTRS, folder);

            if (_imagesLoaded)
            {
                string imgPath = Path.Combine(Path.GetDirectoryName(folder)!, "modifiedImages.txt");
                Exporter.ExportImages(_data, TransformTool.CurrentTRS, imgPath);
            }

            Log("Export started...");
        }

        // ---- helpers --------------------------------------------------------
        private void RefreshStatusDots()
        {
            PointsStatusDot.color  = _data.IsLoaded  ? ColorOk : ColorIdle;
            CamerasStatusDot.color = _camerasLoaded  ? ColorOk : ColorIdle;
            ImagesStatusDot.color  = _imagesLoaded   ? (_camerasLoaded ? ColorOk : ColorPending) : ColorIdle;
        }

        private void UpdateBoxLabels()
        {
            if (BoxCropTool == null) return;
            if (BoxPosLabel  != null)
                BoxPosLabel.text  = $"Pos ({BoxCropTool.BoxPosition.x:F2}, {BoxCropTool.BoxPosition.y:F2}, {BoxCropTool.BoxPosition.z:F2})";
            if (BoxSizeLabel != null)
                BoxSizeLabel.text = $"Size ({BoxCropTool.BoxSize.x:F2}, {BoxCropTool.BoxSize.y:F2}, {BoxCropTool.BoxSize.z:F2})";
        }

        private void Log(string msg)
        {
            Debug.Log(msg);
            if (LogText) LogText.text += $"\n[{System.DateTime.Now:HH:mm:ss}] {msg}";
        }

        private static void RegisterTransformSlider(Slider s, UnityEngine.Events.UnityAction<float> onChange,
                                                    System.Action onCommit)
        {
            s.onValueChanged.AddListener(onChange);

            // Detect pointer-up to commit
            var trigger = s.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var entry   = new UnityEngine.EventSystems.EventTrigger.Entry
            {
                eventID = UnityEngine.EventSystems.EventTriggerType.PointerUp
            };
            entry.callback.AddListener(_ => onCommit());
            trigger.triggers.Add(entry);
        }
    }
}
