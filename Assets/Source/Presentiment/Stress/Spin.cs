using UnityEngine;

namespace Presentiment
{
    // The one animation every approach plays, so they all have the same work to do.
    public class Spin : MonoBehaviour
    {
        // Set before the objects are created; a still object is posed once and left alone,
        // so it dirties no transforms.
        public static bool Animate = true;

        public const float TeapotTilt = -20f; // seen from a little above

        // Of the axis it turns about, in degrees away from the viewer.
        public float Tilt
        {
            get => _tilt;
            set
            {
                _tilt = value;
                OnEnable();
            }
        }

        private float _tilt = 20f;

        private void OnEnable() => Pose(Animate ? Time.time * 45f : 30f);

        private void Update()
        {
            if (Animate) Pose(Time.time * 45f);
        }

        // As it is at another time, until the next frame.
        public void PoseAt(float time) => Pose(Animate ? time * 45f : 30f);

        private void Pose(float angle) => transform.localRotation = Quaternion.Euler(_tilt, angle, 0f);
    }
}
