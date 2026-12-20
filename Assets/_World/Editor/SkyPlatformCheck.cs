using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Menu "Tools/Forest Level/Check Platform Clearance": measures, in the open scene, the smallest gap
    /// between the path of every moving platform and the floating rocks (renderer bounds + their bobbing).
    /// A negative gap means a platform goes through a rock.
    /// </summary>
    public static class SkyPlatformCheck
    {
        [MenuItem("Tools/Forest Level/Check Platform Clearance")]
        public static void Check()
        {
            var platforms = Object.FindObjectsByType<MovingPlatform>();
            var rocks = Object.FindObjectsByType<FloatingBob>()
                .Where(f => f.GetComponent<MovingPlatform>() == null && f.GetComponentInChildren<MeshRenderer>() != null).ToArray();
            float worst = float.MaxValue;
            string worstPair = "none";
            foreach (MovingPlatform p in platforms)
            {
                Vector3 travel = new SerializedObject(p).FindProperty("travel").vector3Value;
                Bounds pb = p.GetComponent<Renderer>().bounds;
                float half = Mathf.Max(pb.extents.x, pb.extents.z);
                foreach (FloatingBob rock in rocks)
                {
                    // solid meshes only (waterfalls, particles and trails have huge bounds)
                    Bounds rb = rock.GetComponentsInChildren<MeshRenderer>().Select(r => r.bounds)
                        .Aggregate((a, b) => { a.Encapsulate(b); return a; });
                    float bob = new SerializedObject(rock).FindProperty("bobAmplitude").floatValue;
                    rb.Expand(new Vector3(0f, bob * 2f, 0f));
                    for (int i = 0; i <= 40; i++)
                    {
                        Vector3 c = pb.center + travel * (i / 40f);
                        float gap = Mathf.Sqrt(rb.SqrDistance(c)) - half;
                        if (gap < worst) { worst = gap; worstPair = $"{p.name} at {c} / {rock.name} bounds {rb.center} size {rb.size}"; }
                    }
                }
            }
            Debug.Log($"[Sky Level] Platform clearance: smallest gap = {worst:0.0} m ({worstPair}), {platforms.Length} platforms, {rocks.Length} floating objects checked.");
        }
    }
}
