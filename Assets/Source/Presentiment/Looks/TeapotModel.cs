using UnityEngine;

namespace Presentiment
{
    // Makes a teapot of an empty prefab, which can then have an address without its bundle holding a second copy of
    // the meshes and textures in Resources.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class TeapotModel : MonoBehaviour
    {
        [SerializeField] private Look _look;

        public Look Look { get => _look; set => _look = value; }

        private void Awake()
        {
            GetComponent<MeshFilter>().sharedMesh = Teapots.Mesh;
            Teapots.Dress(GetComponent<MeshRenderer>(), (int)_look, Teapots.LoadedOutline, Teapots.LoadedWidth);
            if (TryGetComponent(out Spin spin)) spin.Tilt = Spin.TeapotTilt;
        }
    }
}
