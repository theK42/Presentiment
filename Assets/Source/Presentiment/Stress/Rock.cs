using UnityEngine;

namespace Presentiment
{
    // Swings a stand-in character from side to side, so that it pushes at its cell's edges.
    public class Rock : MonoBehaviour
    {
        private void OnEnable() => Pose(Spin.Animate ? Time.time : 0.6f);

        private void Update()
        {
            if (Spin.Animate) Pose(Time.time);
        }

        private void Pose(float time) => transform.localRotation = Quaternion.Euler(0f, 0f, 30f * Mathf.Sin(time * 1.3f));
    }
}
