using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 5 - A bridge of floating rune stones that assembles itself when its pedestal is activated.
    /// At start every tile is hidden (no collider = the gap cannot be crossed).
    /// Build(): tile after tile, each stone rises from below, spins into place with a small
    /// overshoot (AnimationCurve) and a puff of arcane particles.
    /// </summary>
    public class RuneBridge : MonoBehaviour
    {
        [SerializeField] private Transform[] tiles;
        [SerializeField] private float delayBetweenTiles = 0.12f;
        [SerializeField] private float tileDuration = 0.6f;
        [SerializeField] private float riseFrom = 4f;
        [SerializeField] private AnimationCurve arrive = new(
            new Keyframe(0f, 0f, 0f, 2.5f), new Keyframe(0.75f, 1.08f), new Keyframe(1f, 1f));
        [SerializeField] private ParticleSystem puff;
        [SerializeField] private bool startBuilt;

        public bool IsBuilt { get; private set; }

        private Vector3[] targetPos;
        private Quaternion[] targetRot;
        private Vector3[] targetScale;

        private void Awake()
        {
            int n = tiles.Length;
            targetPos = new Vector3[n];
            targetRot = new Quaternion[n];
            targetScale = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                targetPos[i] = tiles[i].position;
                targetRot[i] = tiles[i].rotation;
                targetScale[i] = tiles[i].localScale;
                tiles[i].gameObject.SetActive(startBuilt);
            }
            IsBuilt = startBuilt;
        }

        public void Build()
        {
            if (IsBuilt) return;
            IsBuilt = true;
            StartCoroutine(BuildRoutine());
        }

        private IEnumerator BuildRoutine()
        {
            AudioManager.Joue(Sfx.Bridge); 
            CameraEffects.Shake(0.2f);
            for (int i = 0; i < tiles.Length; i++)
            {
                StartCoroutine(TileRoutine(i));
                yield return new WaitForSeconds(delayBetweenTiles);
            }
        }

        private IEnumerator TileRoutine(int i)
        {
            Transform tile = tiles[i];
            tile.gameObject.SetActive(true);
            Vector3 from = targetPos[i] - Vector3.up * riseFrom;
            Quaternion spin = Quaternion.Euler(0f, 160f, 0f);

            if (puff != null)
            {
                puff.transform.position = targetPos[i];
                puff.Emit(18);
            }

            for (float t = 0f; t < 1f; t += Time.deltaTime / tileDuration)
            {
                float k = arrive.Evaluate(t);
                tile.position = Vector3.LerpUnclamped(from, targetPos[i], k);
                tile.rotation = Quaternion.SlerpUnclamped(spin * targetRot[i], targetRot[i], Mathf.Clamp01(k));
                tile.localScale = targetScale[i] * Mathf.Clamp(k, 0.2f, 1.1f);
                yield return null;
            }
            tile.position = targetPos[i];
            tile.rotation = targetRot[i];
            tile.localScale = targetScale[i];
        }
    }
}
