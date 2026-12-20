using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// Put this on anything the camera can lock onto (enemies, targets...).
    /// It registers itself in a static list so the camera does not need FindObjectsOfType every frame.
    /// </summary>
    public class LockOnTarget : MonoBehaviour
    {
        public static readonly List<LockOnTarget> All = new();

        [Tooltip("Point the camera looks at (chest). Defaults to this transform + 1.2m.")]
        [SerializeField] private Transform lockPoint;

        public Transform LockPoint => lockPoint != null ? lockPoint : transform;

        private void Awake()
        {
            if (lockPoint == null)
            {
                lockPoint = new GameObject("LockPoint").transform;
                lockPoint.SetParent(transform, false);
                lockPoint.localPosition = Vector3.up * 1.2f;
            }
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);
    }
}
