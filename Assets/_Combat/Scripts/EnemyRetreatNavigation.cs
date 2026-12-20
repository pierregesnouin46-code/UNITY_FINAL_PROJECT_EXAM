using UnityEngine;
using UnityEngine.AI;

namespace FinalProject.Combat
{
    internal static class EnemyRetreatNavigation
    {
        public static bool SetNextDestination(NavMeshAgent agent, Transform enemy, Transform threat, float speed)
        {
            if (agent == null || !agent.isOnNavMesh || enemy == null || threat == null) return false;

            Vector3 away = enemy.position - threat.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -enemy.forward;
            float currentDistance = away.magnitude;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            float lookAhead = Mathf.Max(3f, speed * 1.5f);
            int sideSign = Random.value < 0.5f ? 1 : -1;

            for (int i = 0; i < 5; i++)
            {
                Vector3 direction = i == 0 ? away
                    : (away + side * (i <= 2 ? 0.7f : 1.5f) * ((i & 1) == 1 ? sideSign : -sideSign)).normalized;
                Vector3 desired = enemy.position + direction * lookAhead;
                if (!NavMesh.SamplePosition(desired, out NavMeshHit destination, 1.5f, agent.areaMask)) continue;
                Vector3 fromThreat = destination.position - threat.position;
                fromThreat.y = 0f;
                if (fromThreat.magnitude <= currentDistance + 0.5f) continue;

                NavMeshPath path = new NavMeshPath();
                if (!NavMesh.CalculatePath(agent.nextPosition, destination.position, agent.areaMask, path)
                    || path.status != NavMeshPathStatus.PathComplete || !agent.SetDestination(destination.position))
                    continue;

                agent.speed = speed;
                agent.stoppingDistance = 0.15f;
                agent.isStopped = false;
                return true;
            }
            return false;
        }
    }
}
