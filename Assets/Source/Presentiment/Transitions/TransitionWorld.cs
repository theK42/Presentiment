using System.Collections.Generic;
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
            Object.Destroy(Root.gameObject);
            foreach (var material in _materials) Object.Destroy(material);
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
