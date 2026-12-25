using System.Collections.Generic;
using Heartwood.Rendering;
using UnityEngine;

namespace Presentiment
{
    // One of the two 3D worlds a transition goes between: a bright meadow of scattered shapes
    // and a dark neon night of pillars and floating capsules. Each has its own camera and its
    // own light, and they sit far apart so neither camera can see the other.
    internal class TransitionWorld
    {
        public Transform Root;
        public Camera Camera;

        private Vector3 _center;
        private float _radius, _height, _speed;
        private readonly List<Transform> _floaters = new();
        private readonly List<Vector3> _anchors = new();
        private readonly List<Material> _materials = new();
        private readonly Dictionary<Color, Material> _byColor = new();
        private Material _source;
        private GameObject _mask;
        private Mesh _glow;
        private float _fieldOfView, _maskedFieldOfView;

        public static TransitionWorld Build(int index, Material source, int objects, int fillLayers, Material fill)
        {
            var world = new TransitionWorld { _source = source };
            world.Make(index, objects);
            world.AddFill(fillLayers, fill);
            return world;
        }

        public void Update(float time, int index)
        {
            var angle = time * _speed + index * 2f;
            Camera.transform.position = _center + new Vector3(Mathf.Cos(angle) * _radius, _height, Mathf.Sin(angle) * _radius);
            Camera.transform.LookAt(_center);
            for (var i = 0; i < _floaters.Count; i++)
                _floaters[i].position = _anchors[i] + Vector3.up * (Mathf.Sin(time * 0.9f + i) * 0.8f);
        }

        // Everything as it is at a time, for a sequence made within one frame.
        public void Pose(float time, int index)
        {
            Update(time, index);
            foreach (var spin in Root.GetComponentsInChildren<Spin>()) spin.PoseAt(time);
        }

        // Watch from somewhere else: how far away, how high, and the vertical field of view.
        public void View(float radius, float height, float fieldOfView)
        {
            _radius = radius;
            _height = height;
            Camera.fieldOfView = fieldOfView;
        }

        // From the camera to what it looks at.
        public float Distance => Vector3.Distance(Camera.transform.position, _center);

        // A teapot in each look, on the ground around the middle, so at different distances from the camera.
        // hull: width of their outline in screen heights, or 0 for none.
        public void AddTeapots(float hull)
        {
            const float ring = 7f, size = 2.6f;
            var mesh = Teapots.Mesh;
            for (var i = 0; i < Teapots.Looks; i++)
            {
                var angle = (i * 120f + 100f) * Mathf.Deg2Rad;
                var spot = new Vector3(Mathf.Cos(angle) * ring, -mesh.bounds.min.y * size, Mathf.Sin(angle) * ring);
                // Nothing else may stand in the same place.
                foreach (Transform other in Root)
                {
                    var away = other.localPosition - spot;
                    away.y = 0f;
                    if (other.localScale.x < 10f && other.GetComponent<MeshRenderer>() != null && away.magnitude < size + 1f)
                        other.gameObject.SetActive(false);
                }

                var go = new GameObject("Teapot", typeof(MeshFilter), typeof(MeshRenderer), typeof(Spin));
                go.transform.SetParent(Root, false);
                go.transform.localPosition = spot;
                go.transform.localScale = Vector3.one * size;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterials = Teapots.Materials(i, hull);
                go.GetComponent<Spin>().Tilt = 0f;
            }
        }

        // Panes and balls of glass among the shapes, and soft glowing particles in the air. Returns their
        // materials, which the caller may change but this destroys.
        public Material[] AddTransparent(Material source, int glass, int particles, int index)
        {
            var random = new System.Random(index + 31);
            float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
            Vector3 Spot(float low, float high)
            {
                var angle = Range(0f, Mathf.PI * 2f);
                var distance = Range(4f, 26f);
                return Root.position + new Vector3(Mathf.Cos(angle) * distance, Range(low, high), Mathf.Sin(angle) * distance);
            }

            var tints = new[] { new Color(0.6f, 0.85f, 1f, 0.35f), new Color(1f, 0.6f, 0.75f, 0.35f), new Color(0.7f, 1f, 0.75f, 0.35f) };
            var materials = new Material[tints.Length + 1];
            for (var i = 0; i < tints.Length; i++) _materials.Add(materials[i] = new Material(source) { color = tints[i] });
            for (var i = 0; i < glass; i++)
            {
                var ball = i % 3 == 2;
                var go = GameObject.CreatePrimitive(ball ? PrimitiveType.Sphere : PrimitiveType.Cube);
                Object.Destroy(go.GetComponent<Collider>());
                go.name = "Glass";
                go.transform.SetParent(Root, true);
                var size = Range(2f, 4f);
                go.transform.position = Spot(0f, 0f) + Vector3.up * (0.5f * size + 0.1f);
                go.transform.rotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                go.transform.localScale = ball ? Vector3.one * size : new Vector3(size * 1.3f, size, 0.08f);
                go.GetComponent<MeshRenderer>().sharedMaterial = materials[i % tints.Length];
            }

            var glow = materials[tints.Length] = new Material(source) { color = Color.white };
            glow.SetFloat("_Particle", 1f);
            _materials.Add(glow);
            if (particles <= 0) return materials;

            // One mesh of quads, which the shader turns to the camera.
            var positions = new Vector3[particles * 4];
            var uvs = new Vector3[particles * 4];
            var colors = new Color[particles * 4];
            var triangles = new int[particles * 6];
            for (var i = 0; i < particles; i++)
            {
                var spot = Spot(0.5f, 9f) - Root.position;
                var size = Range(0.06f, 0.16f);
                var color = Color.HSVToRGB(Range(0.05f, 0.16f), Range(0.2f, 0.7f), 0.9f);
                for (var k = 0; k < 4; k++)
                {
                    positions[4 * i + k] = spot;
                    uvs[4 * i + k] = new Vector3(k & 1, k >> 1, size);
                    colors[4 * i + k] = color.linear;
                }

                var t = new[] { 0, 1, 2, 2, 1, 3 };
                for (var k = 0; k < 6; k++) triangles[6 * i + k] = 4 * i + t[k];
            }

            _glow = new Mesh { name = "Particles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = positions, colors = colors, triangles = triangles };
            _glow.SetUVs(0, uvs);
            _glow.bounds = new Bounds(Vector3.zero, Vector3.one * 80f);
            var air = new GameObject("Particles", typeof(MeshFilter), typeof(MeshRenderer));
            air.transform.SetParent(Root, false);
            air.GetComponent<MeshFilter>().sharedMesh = _glow;
            var renderer = air.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = glow;
            renderer.sortingOrder = 1; // after the glass: they add light, so it matters little
            return materials;
        }

        // Strings of warm lights, and as many again of all colours on their own in the air. The caller disposes of them.
        public LensLights AddLights(Material material, int count, int index)
        {
            var random = new System.Random(index + 53);
            float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
            Vector3 Spot(float near, float far, float low, float high)
            {
                var angle = Range(0f, Mathf.PI * 2f);
                var distance = Range(near, far);
                return new Vector3(Mathf.Cos(angle) * distance, Range(low, high), Mathf.Sin(angle) * distance);
            }

            const int perString = 15;
            var lights = new Vector4[count];
            var colors = new Color[count];
            Vector3 from = default, to = default;
            for (var i = 0; i < count; i++)
            {
                Vector3 spot;
                if (i < count / 2)
                {
                    var along = i % perString / (perString - 1f);
                    if (i % perString == 0)
                    {
                        from = Spot(5f, 26f, 5f, 8f);
                        to = from + Quaternion.Euler(0f, Range(0f, 360f), 0f) * new Vector3(Range(9f, 14f), Range(-1f, 1f), 0f);
                    }

                    spot = Vector3.Lerp(from, to, along) + Vector3.down * (6f * along * (1f - along));
                    colors[i] = Color.HSVToRGB(Range(0.07f, 0.12f), Range(0.45f, 0.65f), 1f);
                }
                else
                {
                    spot = Spot(3f, 38f, 0.6f, 10f);
                    colors[i] = Color.HSVToRGB(Range(0f, 1f), Range(0.3f, 0.8f), 1f);
                }

                lights[i] = new Vector4(spot.x, spot.y, spot.z, Range(0.03f, 0.06f));
            }

            return new LensLights(Root, material, lights, colors);
        }

        // Bars around the viewport, just past the near plane, that write depth before anything
        // else draws. The camera stays full screen, so its field of view is changed while they
        // are up, to show between the bars what a camera with that viewport would show.
        public void AddMask(Rect viewport, Material material)
        {
            const float distance = 0.31f;
            _fieldOfView = Camera.fieldOfView;
            var half = Mathf.Tan(_fieldOfView * 0.5f * Mathf.Deg2Rad) / viewport.height;
            _maskedFieldOfView = 2f * Mathf.Atan(half) * Mathf.Rad2Deg;
            var height = 2f * distance * half;
            var width = height * Screen.width / Screen.height;

            _mask = new GameObject("Letterbox mask");
            _mask.transform.SetParent(Camera.transform, false);
            var mesh = QuadMesh();
            void Bar(Rect area)
            {
                if (area.width <= 0.0001f || area.height <= 0.0001f) return;
                var go = new GameObject("Bar", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(_mask.transform, false);
                go.transform.localPosition = new Vector3((area.center.x - 0.5f) * width, (area.center.y - 0.5f) * height, distance);
                go.transform.localScale = new Vector3(area.width * width, area.height * height, 1f);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            Bar(new Rect(0f, 0f, viewport.xMin, 1f));
            Bar(new Rect(viewport.xMax, 0f, 1f - viewport.xMax, 1f));
            Bar(new Rect(0f, 0f, 1f, viewport.yMin));
            Bar(new Rect(0f, viewport.yMax, 1f, 1f - viewport.yMax));
            _mask.SetActive(false);
        }

        public void SetMasked(bool masked)
        {
            if (_mask == null) return;
            _mask.SetActive(masked);
            Camera.fieldOfView = masked ? _maskedFieldOfView : _fieldOfView;
        }

        private static Mesh QuadMesh()
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var mesh = quad.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(quad);
            return mesh;
        }

        public void Destroy()
        {
            if (Root != null) Object.Destroy(Root.gameObject);
            foreach (var material in _materials) Object.Destroy(material);
            if (_glow != null) Object.Destroy(_glow);
        }

        // Stacked full-screen layers in front of the camera: a synthetic fill-rate load that costs
        // in proportion to the pixels the camera covers.
        private void AddFill(int layers, Material fill)
        {
            if (layers <= 0 || fill == null) return;
            var mesh = QuadMesh();
            for (var i = 0; i < layers; i++)
            {
                var go = new GameObject($"Fill {i}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(Camera.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, 1f + i * 0.001f);
                go.transform.localScale = new Vector3(12f, 6f, 1f); // past the edges at any aspect
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = fill;
            }
        }

        private void Make(int index, int objects)
        {
            var night = index == 1;
            var origin = new Vector3(night ? 2000f : 0f, 0f, 0f);
            Root = new GameObject(night ? "Night world" : "Meadow world").transform;
            Root.position = origin;

            var random = new System.Random(index + 7);
            float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

            Color[] palette = night
                ? new[] { new Color(0.1f, 0.85f, 0.8f), new Color(0.9f, 0.2f, 0.7f), new Color(0.45f, 0.3f, 1f) }
                : new[] { new Color(1f, 0.55f, 0.2f), new Color(0.95f, 0.8f, 0.25f), new Color(0.9f, 0.35f, 0.3f), new Color(0.95f, 0.95f, 0.9f) };

            Shape(PrimitiveType.Cylinder, origin + new Vector3(0f, -0.05f, 0f), new Vector3(90f, 0.05f, 90f),
                night ? new Color(0.12f, 0.09f, 0.2f) : new Color(0.35f, 0.65f, 0.3f), false);

            if (night)
                Shape(PrimitiveType.Cube, origin + new Vector3(0f, 5f, 0f), Vector3.one * 3.5f, new Color(0.3f, 0.95f, 1f), true);
            else
                Shape(PrimitiveType.Sphere, origin + new Vector3(0f, 3f, 0f), Vector3.one * 5f, new Color(1f, 0.5f, 0.15f), true);

            for (var i = 0; i < objects; i++)
            {
                var angle = Range(0f, Mathf.PI * 2f);
                var distance = Range(6f, 34f);
                var spot = origin + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                var color = palette[random.Next(palette.Length)];

                if (night)
                {
                    if (i % 3 == 0)
                    {
                        var height = Range(3f, 12f);
                        var width = Range(0.8f, 1.6f);
                        Shape(PrimitiveType.Cylinder, spot + Vector3.up * (height * 0.5f), new Vector3(width, height * 0.5f, width), color, false);
                    }
                    else
                    {
                        var floater = Shape(PrimitiveType.Capsule, spot + Vector3.up * Range(3f, 9f), Vector3.one * Range(0.8f, 1.6f), color, true);
                        _floaters.Add(floater);
                        _anchors.Add(floater.position);
                    }
                }
                else
                {
                    var size = Range(0.8f, 2.4f);
                    var type = (PrimitiveType)(new[] { 0, 3, 1 }[i % 3]); // sphere, cube, capsule
                    Shape(type, spot + Vector3.up * (size * 0.5f), Vector3.one * size, color, true);
                }
            }

            _center = origin + new Vector3(0f, 2.5f, 0f);
            _radius = night ? 15f : 17f;
            _height = night ? 3.5f : 7f;
            _speed = night ? -0.35f : 0.25f;

            var camera = new GameObject(night ? "Night camera" : "Meadow camera").AddComponent<Camera>();
            camera.transform.SetParent(Root, true);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = night ? new Color(0.04f, 0.02f, 0.1f) : new Color(0.52f, 0.75f, 0.96f);
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 150f;
            camera.depth = 10f;
            camera.enabled = false;
            Camera = camera;

            var lighting = camera.gameObject.AddComponent<CameraLighting>();
            lighting.SceneLight = false;
            lighting.LightDirection = night ? new Vector3(0.5f, 0.6f, 0.4f) : new Vector3(-0.4f, 0.8f, -0.35f);
            lighting.LightColor = night ? new Color(0.45f, 0.55f, 0.95f) : new Color(0.85f, 0.78f, 0.68f);
            lighting.Ambient = night ? new Color(0.22f, 0.15f, 0.4f) : new Color(0.4f, 0.45f, 0.55f);
        }

        private Transform Shape(PrimitiveType type, Vector3 position, Vector3 scale, Color color, bool spin)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(Root, true);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Material(color);
            if (spin) go.AddComponent<Spin>();
            return go.transform;
        }

        private Material Material(Color color)
        {
            if (_byColor.TryGetValue(color, out var material)) return material;
            material = new Material(_source) { color = color };
            _materials.Add(material);
            return _byColor[color] = material;
        }
    }
}
