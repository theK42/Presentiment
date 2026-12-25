using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Presentiment
{
    // Which camera draws the canvases.
    public enum UiCamera
    {
        Shared,       // the world's own camera: the UI sits in the world and the world cuts through it
        Orthographic, // a second, orthographic camera stacked on top that clears depth
        Perspective,  // the same, but with the world camera's field of view
    }

    public class WorldSettings
    {
        public bool Enabled;
        public bool Perspective;
        public float Fov;
        public int Clutter;   // pillars and floating spheres, a quarter of them nearer than the UI
        public float Speed;   // multiplies everything that moves
        public bool Slab;     // a tilted wall that sweeps back and forth through the UI plane
        public bool Flyers;   // spheres that fly at the camera, through the UI plane
        public bool Glass;    // see-through panes in front of and behind the UI plane
        public bool Sway;     // the camera looks gently around
        public UiCamera UiCamera = UiCamera.Shared;
        public bool Post;     // heavy post-processing on the whole scene: grey, vignette, bloom, tonemapping
        public bool UiPost;   // whether the UI camera applies post-processing too
        public bool Sun;      // a strong orange sun instead of the mild one
        public bool Ambient;  // strong magenta ambient light instead of the mild blue one
        public bool Fog;      // thick green fog, from the camera out to the far pillars
        public bool Bolt;     // a bright cyan point light that flies around at the depth of the UI
        public bool UiAmbient;   // UI models use their own ambient light and no fog, not the scene's
        public bool PerCamera;   // the world camera lights models from the scene, the UI camera with the UI's light
        public Color? UiLightColor;   // the UI camera's light and ambient, with PerCamera; null for the defaults
        public Color? UiLightAmbient;
        public Vector3? UiLightDirection;
        public bool WorldModels; // the table's knots, with the very same materials, standing in the world
        public bool LightLayers; // the world's lights and objects use rendering layer 2, the UI's models and its own light layer 1
        public bool SceneLight; // UI models are lit by the scene's lights, ambient and fog, as a Lit shader would
        public int UiRenderer = -1; // the UI camera's renderer, an index into the pipeline asset's list; -1 for the default

        public WorldSettings Clone() => (WorldSettings)MemberwiseClone();

        public static WorldSettings Default => new()
        {
            Enabled = true, Perspective = true, Fov = 60f, Clutter = 60, Speed = 1f,
            Slab = true, Flyers = true, Glass = true, Sway = true, UiCamera = UiCamera.Orthographic,
        };
    }

    // A busy 3D world behind (and, deliberately, in front of) a Screen Space - Camera canvas.
    // The canvas hangs 100 units from the camera, so anything nearer than that and opaque
    // is drawn over the UI, and anything that crosses that plane cuts the UI in two.
    public class WorldRunner : MonoBehaviour
    {
        public const float UiPlane = 100f; // TableRunner and StressRunner's planeDistance
        private const float GroundY = -40f;

        [SerializeField] private Camera _camera;
        [SerializeField] private Material[] _solids;
        [SerializeField] private Material _ground;
        [SerializeField] private Material _glass;

        public const string LayerName = "WorldLayer";
        private const int WorldLayerMask = 2; // rendering layer 2; the default layer, 1, is the UI's

        public static WorldRunner Instance { get; private set; }

        // What a canvas should render with: the stacked UI camera when there is one.
        public static Camera CanvasCamera(Camera fallback) =>
            Instance != null && Instance._uiCamera != null ? Instance._uiCamera : fallback;

        public WorldSettings Settings { get; private set; }
        public bool Showing => _root != null;

        private Transform _root;
        private Transform _slab;
        private readonly List<Transform> _flyers = new();
        private readonly List<float> _flyerSpeeds = new();
        private readonly List<Transform> _panes = new();
        private Texture2D _checker;
        private Material _groundInstance;
        private GameObject _sun;
        private Camera _uiCamera;
        private GameObject _bolt;
        private GameObject _uiSun;
        private CameraLighting _worldLighting;
        private bool _wasLayers;
        private bool _wasFog;
        private Color _wasFogColor;
        private FogMode _wasFogMode;
        private float _wasFogStart, _wasFogEnd;
        private GameObject _volume;
        private bool _wasPost;
        private int _wasMask;
        private int _layer;

        private bool _saved;
        private bool _wasOrthographic;
        private float _wasSize, _wasFov;
        private Vector3 _wasPosition;
        private Quaternion _wasRotation;
        private UnityEngine.Rendering.AmbientMode _wasAmbientMode;
        private Color _wasAmbient;
        private Vector3 _cameraHome;

        private void Awake()
        {
            Instance = this;
            Settings = WorldSettings.Default;
            Settings.Enabled = false;
        }

        public void Apply(WorldSettings settings)
        {
            Clear();
            Settings = settings;
            if (!settings.Enabled) return;

            Save();
            _camera.orthographic = !settings.Perspective;
            _camera.fieldOfView = settings.Fov;
            _cameraHome = _wasPosition;
            _camera.transform.SetPositionAndRotation(_cameraHome, Quaternion.identity);
            _layer = LayerMask.NameToLayer(LayerName);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = settings.Ambient ? new Color(1.1f, 0.15f, 0.9f) : new Color(0.42f, 0.46f, 0.55f);
            if (settings.Fog)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = new Color(0.2f, 0.8f, 0.3f);
                RenderSettings.fogStartDistance = 40f;
                RenderSettings.fogEndDistance = 260f;
            }
            Shader.SetGlobalFloat("_PresentimentSceneLight", settings.SceneLight ? 1f : 0f);
            Shader.SetGlobalVector("_PresentimentUiAmbient", settings.UiAmbient ? new Vector4(0.3f, 0.3f, 0.3f, 1f) : Vector4.zero);

            _sun = new GameObject("WorldSun", typeof(Light));
            var sun = _sun.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = settings.Sun ? 3.5f : 1.1f;
            sun.color = settings.Sun ? new Color(1f, 0.45f, 0.1f) : new Color(1f, 0.95f, 0.85f);
            sun.shadows = LightShadows.None;
            _sun.layer = _layer;
            _sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            if (settings.LightLayers)
            {
                _wasLayers = SetRenderingLayers(true);
                sun.GetUniversalAdditionalLightData().renderingLayers = WorldLayerMask;

                // The UI's own light, so that its models are not left in the dark.
                _uiSun = new GameObject("UiSun", typeof(Light));
                var uiSun = _uiSun.GetComponent<Light>();
                uiSun.type = LightType.Directional;
                uiSun.intensity = 1f;
                uiSun.GetUniversalAdditionalLightData().renderingLayers = 1;
                uiSun.shadows = LightShadows.None;
                _uiSun.transform.rotation = Quaternion.LookRotation(-new Vector3(-0.4f, 0.6f, -0.7f));
            }

            if (settings.Bolt)
            {
                _bolt = new GameObject("WorldBolt", typeof(Light));
                var bolt = _bolt.GetComponent<Light>();
                bolt.type = LightType.Point;
                bolt.color = new Color(0f, 0.9f, 1f);
                bolt.intensity = 1200f;
                bolt.range = 120f;
                bolt.shadows = LightShadows.None;
                _bolt.layer = _layer;
                if (settings.LightLayers) bolt.GetUniversalAdditionalLightData().renderingLayers = WorldLayerMask;
            }

            if (settings.Post) BuildVolume();
            var baseData = _camera.GetUniversalAdditionalCameraData();
            _wasPost = baseData.renderPostProcessing;
            baseData.renderPostProcessing = settings.Post;

            _root = new GameObject("World").transform;
            _root.SetPositionAndRotation(_cameraHome, Quaternion.identity);
            _flyers.Clear();
            _flyerSpeeds.Clear();
            _panes.Clear();
            Build(settings);
            if (settings.WorldModels) BuildModels();
            if (settings.UiCamera != UiCamera.Shared) StackUiCamera(settings);
            Shader.SetGlobalFloat("_ModelSceneFog", settings.Fog ? 1f : 0f);
            if (settings.PerCamera) LightPerCamera(settings);
            Retarget(CanvasCamera(_camera));
            if (TableRunner.Instance != null) TableRunner.Instance.UpdateBackdrop();
        }

        // The world camera draws only the world; a second camera on top draws everything else
        // and starts by clearing depth, so nothing in the world can get in front of the UI.
        private void StackUiCamera(WorldSettings s)
        {
            var go = new GameObject("UiCamera", typeof(Camera));
            _uiCamera = go.GetComponent<Camera>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderType = CameraRenderType.Overlay;
            data.renderPostProcessing = s.UiPost;
            if (s.UiRenderer >= 0) data.SetRenderer(s.UiRenderer);
            _uiCamera.orthographic = s.UiCamera == UiCamera.Orthographic;
            _uiCamera.orthographicSize = 5f;
            _uiCamera.fieldOfView = s.Fov;
            _uiCamera.nearClipPlane = _camera.nearClipPlane;
            _uiCamera.farClipPlane = _camera.farClipPlane;
            _uiCamera.cullingMask = ~((1 << _layer) | LayerMask.GetMask("UIModelLayer", "DoNotRenderLayer"));
            go.transform.SetPositionAndRotation(_cameraHome, Quaternion.identity);

            _camera.cullingMask = 1 << _layer;
            _camera.GetUniversalAdditionalCameraData().cameraStack.Add(_uiCamera);
        }

        private void BuildVolume()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var colors = profile.Add<ColorAdjustments>();
            colors.saturation.Override(-85f);
            colors.colorFilter.Override(new Color(1f, 0.85f, 0.7f));
            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.55f);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(0.7f);
            bloom.intensity.Override(3f);
            var tonemapping = profile.Add<Tonemapping>();
            tonemapping.mode.Override(TonemappingMode.ACES);

            _volume = new GameObject("WorldVolume", typeof(Volume));
            var volume = _volume.GetComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static void Retarget(Camera camera)
        {
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceCamera)
                    canvas.worldCamera = camera;
        }

        public void Clear()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
                Destroy(_root.gameObject);
                _root = null;
            }

            if (_worldLighting != null)
            {
                _worldLighting.enabled = false; // Destroy takes until the end of the frame
                Destroy(_worldLighting);
                _worldLighting = null;
            }

            if (_uiCamera != null)
            {
                _camera.GetUniversalAdditionalCameraData().cameraStack.Remove(_uiCamera);
                Destroy(_uiCamera.gameObject);
                _uiCamera = null;
            }

            if (_volume != null)
            {
                Destroy(_volume.GetComponent<Volume>().sharedProfile);
                Destroy(_volume);
                _volume = null;
                _camera.GetUniversalAdditionalCameraData().renderPostProcessing = _wasPost;
            }

            if (_sun != null) Destroy(_sun);
            _sun = null;
            if (_bolt != null) Destroy(_bolt);
            _bolt = null;
            if (_uiSun != null) Destroy(_uiSun);
            _uiSun = null;
            if (Settings != null && Settings.LightLayers) SetRenderingLayers(_wasLayers);
            Shader.SetGlobalFloat("_PresentimentSceneLight", 0f);
            Shader.SetGlobalFloat("_ModelSceneFog", 0f);
            Shader.SetGlobalVector("_ModelUiAmbient", Vector4.zero);
            Shader.SetGlobalVector("_PresentimentUiAmbient", Vector4.zero);
            _slab = null;
            _flyers.Clear();
            _flyerSpeeds.Clear();
            _panes.Clear();
            if (_groundInstance != null) Destroy(_groundInstance);
            _groundInstance = null;
            Restore();
            Retarget(_camera);
            if (TableRunner.Instance != null) TableRunner.Instance.UpdateBackdrop();
        }

        private void Save()
        {
            if (_saved) return;
            var t = _camera.transform;
            _wasOrthographic = _camera.orthographic;
            _wasSize = _camera.orthographicSize;
            _wasFov = _camera.fieldOfView;
            _wasMask = _camera.cullingMask;
            _wasPosition = t.position;
            _wasRotation = t.rotation;
            _wasAmbientMode = RenderSettings.ambientMode;
            _wasAmbient = RenderSettings.ambientLight;
            _wasFog = RenderSettings.fog;
            _wasFogColor = RenderSettings.fogColor;
            _wasFogMode = RenderSettings.fogMode;
            _wasFogStart = RenderSettings.fogStartDistance;
            _wasFogEnd = RenderSettings.fogEndDistance;
            _saved = true;
        }

        private void Restore()
        {
            if (!_saved) return;
            _camera.orthographic = _wasOrthographic;
            _camera.orthographicSize = _wasSize;
            _camera.fieldOfView = _wasFov;
            _camera.cullingMask = _wasMask;
            _camera.transform.SetPositionAndRotation(_wasPosition, _wasRotation);
            RenderSettings.ambientMode = _wasAmbientMode;
            RenderSettings.ambientLight = _wasAmbient;
            RenderSettings.fog = _wasFog;
            RenderSettings.fogColor = _wasFogColor;
            RenderSettings.fogMode = _wasFogMode;
            RenderSettings.fogStartDistance = _wasFogStart;
            RenderSettings.fogEndDistance = _wasFogEnd;
            _saved = false;
        }

        private void Build(WorldSettings s)
        {
            var random = new System.Random(7);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            Material Solid() => _solids[random.Next(_solids.Length)];

            // Ground, with a checker so that motion and depth read.
            var ground = Primitive(PrimitiveType.Plane, "Ground", _root);
            ground.localScale = new Vector3(300f, 1f, 300f);
            ground.localPosition = new Vector3(0f, GroundY, 0f);
            if (_checker == null)
            {
                _checker = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                _checker.SetPixels32(new[]
                {
                    new Color32(70, 78, 70, 255), new Color32(46, 52, 48, 255),
                    new Color32(46, 52, 48, 255), new Color32(70, 78, 70, 255),
                });
                _checker.Apply();
            }
            _groundInstance = new Material(_ground);
            _groundInstance.SetTexture("_BaseMap", _checker);
            _groundInstance.SetTextureScale("_BaseMap", new Vector2(150f, 150f));
            ground.GetComponent<Renderer>().sharedMaterial = _groundInstance;

            // Pillars, a quarter of them nearer than the UI.
            var pillars = Mathf.RoundToInt(s.Clutter * 0.65f);
            for (var i = 0; i < pillars; i++)
            {
                var d = i % 4 == 0 ? Range(22f, UiPlane - 5f) : Range(UiPlane - 20f, 320f);
                var width = Range(4f, 13f);
                var height = Range(25f, 120f);
                var pillar = Primitive(i % 3 == 0 ? PrimitiveType.Cylinder : PrimitiveType.Cube, "Pillar", _root);
                pillar.localScale = new Vector3(width, i % 3 == 0 ? height * 0.5f : height, width);
                pillar.localPosition = new Vector3(Range(-1.15f, 1.15f) * d, GroundY + height * 0.5f, d);
                pillar.GetComponent<Renderer>().sharedMaterial = Solid();
            }

            // Floating spheres, some of them right on the UI plane.
            var spheres = s.Clutter - pillars;
            for (var i = 0; i < spheres; i++)
            {
                var d = i % 5 == 0 ? Range(UiPlane - 6f, UiPlane + 6f) : Range(35f, 240f);
                var sphere = Primitive(PrimitiveType.Sphere, "Sphere", _root);
                sphere.localScale = Vector3.one * Range(5f, 16f);
                sphere.localPosition = new Vector3(Range(-0.9f, 0.9f) * d, Range(-0.45f, 0.45f) * d, d);
                sphere.GetComponent<Renderer>().sharedMaterial = Solid();
            }

            if (s.Flyers)
                for (var i = 0; i < 8; i++)
                {
                    var flyer = Primitive(i % 2 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube, "Flyer", _root);
                    flyer.localScale = Vector3.one * Range(14f, 30f);
                    flyer.localPosition = new Vector3(Range(-70f, 70f), Range(-35f, 35f), Range(20f, 320f));
                    flyer.GetComponent<Renderer>().sharedMaterial = Solid();
                    _flyers.Add(flyer);
                    _flyerSpeeds.Add(Range(25f, 55f));
                }

            if (s.Slab)
            {
                _slab = Primitive(PrimitiveType.Cube, "Slab", _root);
                _slab.localScale = new Vector3(150f, 90f, 5f);
                _slab.localRotation = Quaternion.Euler(12f, 28f, 8f);
                _slab.localPosition = new Vector3(0f, 0f, UiPlane);
                _slab.GetComponent<Renderer>().sharedMaterial = _solids[0];
            }

            if (s.Glass)
                foreach (var d in new[] { 55f, 85f, 120f })
                {
                    var pane = Primitive(PrimitiveType.Cube, "Glass", _root);
                    pane.localScale = new Vector3(d * 0.9f, d * 0.5f, 0.5f);
                    pane.localPosition = new Vector3((d - 85f) * 0.5f, (85f - d) * 0.25f, d);
                    pane.GetComponent<Renderer>().sharedMaterial = _glass;
                    _panes.Add(pane);
                }
        }

        private void LightPerCamera(WorldSettings s)
        {
            _worldLighting = _camera.gameObject.AddComponent<CameraLighting>();
            _worldLighting.SceneLight = true;
            if (_uiCamera == null) return;

            var ui = _uiCamera.gameObject.AddComponent<CameraLighting>();
            ui.LightColor = s.UiLightColor ?? ui.LightColor;
            ui.Ambient = s.UiLightAmbient ?? ui.Ambient;
            ui.LightDirection = s.UiLightDirection ?? ui.LightDirection;
        }

        // Both of the table's models, off to either side where the table does not cover them.
        private void BuildModels()
        {
            var table = TableRunner.Instance;
            for (var i = 0; i < 2; i++)
            {
                var go = new GameObject("WorldModel", typeof(MeshFilter), typeof(MeshRenderer));
                go.layer = _layer;
                go.GetComponent<MeshFilter>().sharedMesh = table.ModelMesh(i);
                var meshRenderer = go.GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = table.ModelMaterial(i);
                if (Settings.LightLayers) meshRenderer.renderingLayerMask = (uint)WorldLayerMask;
                go.transform.SetParent(_root, false);
                go.transform.localPosition = new Vector3(i == 0 ? -27f : 27f, 0f, 35f);
                go.transform.localScale = Vector3.one * (4.5f / table.MeshRadius);
                go.transform.localRotation = Quaternion.Euler(20f, 30f, 0f);
            }
        }

        // The pipeline asset's "use rendering layers" switch has no public setter. This is an
        // experiment, so reach in; it changes the asset in memory only, and Clear puts it back.
        private static bool SetRenderingLayers(bool on)
        {
            var asset = GraphicsSettings.currentRenderPipeline;
            var field = typeof(UniversalRenderPipelineAsset).GetField("m_SupportsLightLayers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var was = (bool)field.GetValue(asset);
            field.SetValue(asset, on);
            return was;
        }

        private Transform Primitive(PrimitiveType type, string name, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = _layer;
            Destroy(go.GetComponent<Collider>());
            if (Settings.LightLayers) go.GetComponent<Renderer>().renderingLayerMask = (uint)WorldLayerMask;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private void Update()
        {
            if (_root == null) return;
            var speed = Settings.Speed;
            var time = Time.time * speed;
            var dt = Time.deltaTime * speed;

            for (var i = 0; i < _flyers.Count; i++)
            {
                var p = _flyers[i].localPosition;
                p.z -= _flyerSpeeds[i] * dt;
                if (p.z < -15f)
                {
                    p.z = 320f;
                    p.x = Mathf.Sin(i * 12.9898f + time) * 70f;
                    p.y = Mathf.Cos(i * 78.233f + time) * 35f;
                }
                _flyers[i].localPosition = p;
                _flyers[i].Rotate(20f * dt, 35f * dt, 0f, Space.Self);
            }

            if (_bolt != null)
            {
                // Circles the middle of the screen at the depth of the UI, pausing nowhere.
                var a = time * 0.8f;
                _bolt.transform.position = _cameraHome + new Vector3(Mathf.Cos(a) * 20f, Mathf.Sin(a * 1.3f) * 12f, UiPlane - 8f);
            }

            if (_slab != null)
            {
                var p = _slab.localPosition;
                p.z = UiPlane + 45f * Mathf.Sin(time * 0.5f);
                _slab.localPosition = p;
            }

            for (var i = 0; i < _panes.Count; i++)
                _panes[i].localRotation = Quaternion.Euler(0f, 20f * Mathf.Sin(time * 0.3f + i), 0f);

            _camera.transform.rotation = Settings.Sway
                ? Quaternion.Euler(Mathf.Sin(time * 0.3f) * 2.5f, Mathf.Sin(time * 0.4f) * 5f, 0f)
                : Quaternion.identity;
        }

        private void OnDestroy()
        {
            if (_checker != null) Destroy(_checker);
        }
    }
}
