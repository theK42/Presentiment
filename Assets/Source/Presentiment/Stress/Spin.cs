using UnityEngine;

namespace Presentiment
{
    // The one animation every approach plays, so they all have the same work to do.
    public class Spin : MonoBehaviour
    {
        // Set before the objects are created; a still object is posed once and left alone,
        // so it dirties no transforms.
        public static bool Animate = true;

        private void OnEnable() => Pose(Animate ? Time.time * 45f : 30f);

        private void Update()
        {
            if (Animate) Pose(Time.time * 45f);
        }

        // As it is at another time, until the next frame.
        public void PoseAt(float time) => Pose(Animate ? time * 45f : 30f);

        private void Pose(float angle) => transform.localRotation = Quaternion.Euler(20f, angle, 0f);
    }
}
