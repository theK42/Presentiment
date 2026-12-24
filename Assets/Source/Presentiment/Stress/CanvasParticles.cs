using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    // Particles made of UI: simulated here, drawn as quads in one mesh by one CanvasRenderer.
    // Because it is an ordinary Graphic it sorts with the rest of the canvas and obeys
    // Mask and RectMask2D, which a particle system's renderer does not.
    public class CanvasParticles : MaskableGraphic
    {
        private struct Particle
        {
            public Vector2 Position, Velocity;
            public float Size, Age, Life;
            public Color32 Color;
        }

        private readonly Particle[] _particles = new Particle[6000];
        private int _count;

        public Texture Texture { get; set; }
        public int Count => _count;

        public override Texture mainTexture => Texture != null ? Texture : s_WhiteTexture;

        public void Add(Vector2 position, Vector2 velocity, float size, float life, Color32 color)
        {
            if (_count == _particles.Length) return;
            _particles[_count++] = new Particle
                { Position = position, Velocity = velocity, Size = size, Life = life, Color = color };
        }

        public void Clear()
        {
            _count = 0;
            SetVerticesDirty();
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            for (var i = 0; i < _count; i++)
            {
                ref var p = ref _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _particles[i--] = _particles[--_count];
                    continue;
                }
                p.Position += p.Velocity * dt;
            }

            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (var i = 0; i < _count; i++)
            {
                var p = _particles[i];
                var t = p.Age / p.Life;
                var alpha = t < 0.3f ? Mathf.Lerp(1f, 0.8f, t / 0.3f) : Mathf.Lerp(0.8f, 0f, (t - 0.3f) / 0.7f);
                var half = p.Size * Mathf.Lerp(1f, 0.2f, t) * 0.5f;
                var c = p.Color;
                c.a = (byte)(c.a * alpha);

                var v = vh.currentVertCount;
                vh.AddVert(new Vector3(p.Position.x - half, p.Position.y - half), c, new Vector2(0f, 0f));
                vh.AddVert(new Vector3(p.Position.x - half, p.Position.y + half), c, new Vector2(0f, 1f));
                vh.AddVert(new Vector3(p.Position.x + half, p.Position.y + half), c, new Vector2(1f, 1f));
                vh.AddVert(new Vector3(p.Position.x + half, p.Position.y - half), c, new Vector2(1f, 0f));
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v + 2, v + 3, v);
            }
        }
    }
}
