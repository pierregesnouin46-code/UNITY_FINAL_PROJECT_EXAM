using FinalProject.PlayerCamera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace FinalProject.Combat
{
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyLizard : MonoBehaviour, IDamageable
    {
        public enum Stage { Idle, Run, Attack1, Attack2, Hit, Die, Retreat, Reposition }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController controller;
        [SerializeField] private PlayerController target;
        [SerializeField] private Collider navigationGround;

        [Header("Combat")]
        [Min(1f)] [SerializeField] private float maxHealth = 90f;
        [Min(0f)] [SerializeField] private float attackDamage = 12f;
        [Min(0.1f)] [SerializeField] private float detectionRange = 11f;
        [Range(1f, 360f)] [SerializeField] private float visionAngle = 120f;
        [Min(0.1f)] [SerializeField] private float attackRange = 2f;
        [Min(0.1f)] [SerializeField] private float runSpeed = 3.6f;
        [Min(0f)] [SerializeField] private float attackCooldown = 2f;
        [Header("Attack Timing (seconds)")]
        [Min(0.1f)] [SerializeField] private float attackDuration = 1f;

        [Header("Tactics")]
        [Range(0f, 1f)] [SerializeField] private float retreatHealthFraction = 0.35f;
        [Min(0.1f)] [SerializeField] private float retreatHealPerSecond = 10f;
        [Min(0.1f)] [SerializeField] private float repositionDistance = 2.2f;
        [Min(0.1f)] [SerializeField] private float repositionDuration = 1f;
        [Min(0f)] [SerializeField] private float repositionCooldown = 1.5f;

        public Stage CurrentStage { get; private set; } = Stage.Idle;
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;

        private CharacterController body;
        private NavMeshAgent agent;
        private LockOnTarget lockOn;
        private float nextAttackAt;
        private float nextPathUpdate;
        private float attackStartedAt;
        private float nextRetreatPathUpdate;
        private float nextRepositionAt;
        private float repositionUntil;
        private Vector3 spawnPosition;
        private bool engaged;
        private bool attackConnected;
        private bool attackImpactResolved;
        private bool pendingGunReaction;
        private bool retreatResting;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            spawnPosition = transform.position;
            lockOn = GetComponent<LockOnTarget>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                if (controller != null) animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.Play("Base Layer.idle", 0, 0f);
            }
            if (target == null) target = FindAnyObjectByType<PlayerController>();
            if (GetComponent<EnemyHealthBar>() == null) gameObject.AddComponent<EnemyHealthBar>();
            Health = maxHealth;
        }

        private void Start()
        {
            // Use the floor under this enemy. A Terrain-only NavMesh can be below
            // a raised platform even when that platform has a working collider.
            Ray groundRay = new Ray(transform.position + Vector3.up, Vector3.down);
            if (navigationGround != null
                && !navigationGround.Raycast(groundRay, out _, body.height + 2f))
                navigationGround = null;
            if (navigationGround == null)
            {
                RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up,
                    Vector3.down, body.height + 2f, ~0, QueryTriggerInteraction.Ignore);
                float nearest = float.PositiveInfinity;
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < 0.5f
                        || hit.point.y > transform.position.y + 0.2f || hit.distance >= nearest) continue;
                    navigationGround = hit.collider;
                    nearest = hit.distance;
                }
            }

            if (navigationGround == null)
            {
                Debug.LogWarning("[EnemyLizard] No floor collider below this enemy.", this);
                return;
            }

            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                // One NavMesh includes the Terrain and the collidable route up to
                // this platform. Marking only these floors avoids unreadable props.
                bool changed = MarkWalkable(terrain.GetComponent<Collider>());
                changed |= MarkWalkable(navigationGround);
                // In ForestLevel the platform and stairs are siblings. Include the
                // stairs so the boss has a route between platform and Terrain.
                Transform parent = navigationGround.transform.parent;
                if (parent != null)
                {
                    Transform stairs = parent.Find("Stairs");
                    if (stairs != null) changed |= MarkWalkable(stairs.GetComponent<Collider>());
                }
                EnsureNavMesh(terrain.gameObject, CollectObjects.MarkedWithModifier, changed);
            }
            else EnsureNavMesh(navigationGround.gameObject, CollectObjects.Children, false);

            agent = GetComponent<NavMeshAgent>();
            if (agent == null) agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = body.radius;
            agent.height = body.height;
            agent.speed = runSpeed;
            agent.acceleration = 10f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = attackRange * 0.8f;
            agent.updateRotation = false;
            agent.updatePosition = true;

            if (!navigationGround.Raycast(groundRay, out RaycastHit groundHit, body.height + 2f)
                || !NavMesh.SamplePosition(groundHit.point, out NavMeshHit start, 0.5f, NavMesh.AllAreas)
                || Mathf.Abs(start.position.y - groundHit.point.y) > 0.25f
                || !agent.Warp(start.position))
            {
                Debug.LogWarning("[EnemyLizard] No walkable NavMesh on the floor below this enemy.", this);
                agent.enabled = false;
            }
            else agent.isStopped = true;
        }

        private static bool MarkWalkable(Collider floor)
        {
            if (floor == null) return false;
            if (floor.GetComponent<NavMeshModifier>() != null) return false;
            floor.gameObject.AddComponent<NavMeshModifier>();
            return true;
        }

        private static void EnsureNavMesh(GameObject floor, CollectObjects sources, bool changed)
        {
            NavMeshSurface surface = floor.GetComponent<NavMeshSurface>();
            if (surface == null) surface = floor.AddComponent<NavMeshSurface>();
            bool needsBuild = changed || surface.navMeshData == null
                || surface.collectObjects != sources
                || surface.useGeometry != NavMeshCollectGeometry.PhysicsColliders;
            surface.collectObjects = sources;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            if (needsBuild) surface.BuildNavMesh();
        }

        private void Update()
        {
            if (CurrentStage == Stage.Die) return;
            if (target == null)
                target = FindAnyObjectByType<PlayerController>();

            if (!engaged && PlayerInVisionCone()) engaged = true;
            if (CurrentStage != Stage.Retreat && CurrentStage != Stage.Attack1
                && CurrentStage != Stage.Attack2 && TryBeginRetreat()) return;

            if (CurrentStage == Stage.Hit)
            {
                if (!StageFinished("hit")) return;
                if (pendingGunReaction && Time.time >= nextRepositionAt && TryStartReposition())
                {
                    pendingGunReaction = false;
                    return;
                }
                pendingGunReaction = false;
                SetStage(Stage.Idle);
            }

            if (CurrentStage == Stage.Retreat)
            {
                Health = Mathf.Min(maxHealth, Health + retreatHealPerSecond * Time.deltaTime);
                if (Health >= maxHealth * 0.5f)
                {
                    StopMoving();
                    retreatResting = false;
                    pendingGunReaction = false;
                    nextAttackAt = Time.time;
                    SetStage(Stage.Idle);
                }
                else
                {
                    RetreatFromPlayer();
                    return;
                }
            }

            if (CurrentStage == Stage.Reposition)
            {
                if (agent != null && agent.isOnNavMesh && Time.time < repositionUntil
                    && (agent.pathPending || agent.remainingDistance > agent.stoppingDistance + 0.15f))
                {
                    Face(agent.desiredVelocity);
                    return;
                }
                StopMoving();
                SetStage(Stage.Idle);
            }

            if (CurrentStage == Stage.Attack1 || CurrentStage == Stage.Attack2)
            {
                float elapsed = Time.time - attackStartedAt;
                string attackState = CurrentStage == Stage.Attack2 ? "attack2" : "attack1";
                if (PlayerInAttackArc()) target.FreezeMovement(
                    EnemyAttackWindow.RemainingTime(animator, attackState, elapsed, attackDuration));
                if (!attackImpactResolved && elapsed >= attackDuration * EnemyAttackWindow.ImpactFraction)
                {
                    attackImpactResolved = true;
                    attackConnected = HitPlayer();
                }
                if (EnemyAttackWindow.Finished(animator, attackState, elapsed, attackDuration))
                {
                    nextAttackAt = Time.time + attackCooldown;
                    bool shouldReposition = !attackConnected || pendingGunReaction;
                    pendingGunReaction = false;
                    if (shouldReposition && Time.time >= nextRepositionAt && TryStartReposition()) return;
                    SetStage(Stage.Idle);
                }
                return;
            }

            if (!engaged || target == null)
            {
                StopMoving();
                SetStage(Stage.Idle);
                return;
            }

            if (TargetInRange(attackRange))
            {
                StopMoving();
                Face(target.transform.position - transform.position);
                if (Time.time >= nextAttackAt && PlayerInAttackArc())
                    BeginAttack();
                else SetStage(Stage.Idle);
                return;
            }

            SetStage(Stage.Run);
            if (agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = false;
            if (Time.time >= nextPathUpdate)
            {
                if (NavMesh.SamplePosition(target.transform.position, out NavMeshHit destination, 3f, NavMesh.AllAreas))
                    agent.SetDestination(destination.position);
                nextPathUpdate = Time.time + 0.2f;
            }
            Face(agent.desiredVelocity);
        }

        private void LateUpdate()
        {
            // The supplied idle and run clips are not marked to loop.
            if (animator == null || animator.IsInTransition(0)
                || (CurrentStage != Stage.Idle && CurrentStage != Stage.Run
                    && CurrentStage != Stage.Retreat && CurrentStage != Stage.Reposition)) return;
            string stateName = CurrentStage == Stage.Idle || (CurrentStage == Stage.Retreat && retreatResting)
                ? "Base Layer.idle" : "Base Layer.run";
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName(stateName) && state.normalizedTime >= 1f)
                animator.Play(stateName, 0, 0f);
        }

        public void TakeHit(HitInfo hit)
        {
            if (CurrentStage == Stage.Die || hit.Damage <= 0f) return;
            Health = Mathf.Max(0f, Health - hit.Damage);
            AudioManager.Joue(Sfx.LizardDamage);
            if (Health <= 0f)
            {
                StopMoving();
                SetStage(Stage.Die);
                if (agent != null) agent.enabled = false;
                if (lockOn != null) lockOn.enabled = false;
                body.enabled = false;
                EnemyRagdoll.Activate(animator, body, hit);
                return;
            }
            engaged = true;
            pendingGunReaction |= hit.Technique == "M1911 Handgun";
            if (CurrentStage == Stage.Retreat) return;
            if (CurrentStage == Stage.Attack1 || CurrentStage == Stage.Attack2) return;
            StopMoving();
            SetStage(Stage.Hit, true);
        }

        private void BeginAttack()
        {
            if (!PlayerInAttackArc()) return;
            StopMoving();
            attackStartedAt = Time.time;
            attackConnected = false;
            attackImpactResolved = false;
            SetStage(Random.Range(0, 2) == 0 ? Stage.Attack1 : Stage.Attack2);
            AudioManager.Joue(Sfx.LizardAttack);
            target.FreezeMovement(attackDuration);
        }

        private bool HitPlayer()
        {
            if (!PlayerInAttackArc()) return false;
            PlayerHealth health = target.GetComponent<PlayerHealth>();
            if (health == null) return false;
            float previousHealth = health.Health;
            health.TakeHit(new HitInfo { Damage = attackDamage, Source = gameObject });
            return health.Health < previousHealth;
        }

        private bool PlayerInAttackArc()
        {
            if (!TargetInRange(attackRange + 0.2f)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            return direction.sqrMagnitude <= 0.001f
                || Vector3.Dot(transform.forward, direction.normalized) >= 0.45f;
        }

        private bool PlayerInVisionCone()
        {
            if (!TargetInRange(detectionRange)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.001f) return true;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.001f
                && Vector3.Dot(forward.normalized, direction.normalized)
                    >= Mathf.Cos(visionAngle * 0.5f * Mathf.Deg2Rad);
        }

        private bool TryBeginRetreat()
        {
            if (!engaged || Health >= maxHealth * retreatHealthFraction)
                return false;
            nextRetreatPathUpdate = 0f;
            retreatResting = false;
            StopMoving();
            SetStage(Stage.Retreat);
            RetreatFromPlayer();
            return true;
        }

        private void RetreatFromPlayer()
        {
            if (target == null || agent == null || !agent.isOnNavMesh)
            {
                RestDuringRetreat();
                return;
            }
            if (Time.time >= nextRetreatPathUpdate
                || (agent.hasPath && !agent.pathPending
                    && agent.remainingDistance <= agent.stoppingDistance + 0.15f))
            {
                bool stillMoving = !agent.isStopped && (agent.pathPending ||
                    (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.15f));
                if (EnemyRetreatNavigation.SetNextDestination(agent, transform, target.transform, runSpeed))
                {
                    if (retreatResting)
                    {
                        retreatResting = false;
                        if (animator != null) animator.CrossFadeInFixedTime("Base Layer.run", 0.1f);
                    }
                }
                else if (!stillMoving) RestDuringRetreat();
                nextRetreatPathUpdate = Time.time + 0.4f;
            }
            if (!retreatResting) Face(agent.desiredVelocity);
        }

        private void RestDuringRetreat()
        {
            StopMoving();
            if (retreatResting) return;
            retreatResting = true;
            if (animator != null) animator.CrossFadeInFixedTime("Base Layer.idle", 0.1f);
        }

        private bool TryStartReposition()
        {
            if (target == null || agent == null || !agent.isOnNavMesh) return false;
            Vector3 away = transform.position - target.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            int sideSign = Random.value < 0.5f ? 1 : -1;
            for (int i = 0; i < 2; i++)
            {
                Vector3 direction = (side * (i == 0 ? sideSign : -sideSign) + away * 0.25f).normalized;
                Vector3 desired = transform.position + direction * repositionDistance;
                if (!NavMesh.SamplePosition(desired, out NavMeshHit destination, 1f, agent.areaMask)
                    || Vector3.Distance(destination.position, spawnPosition) > detectionRange * 1.5f)
                    continue;
                NavMeshPath path = new NavMeshPath();
                if (!NavMesh.CalculatePath(agent.nextPosition, destination.position, agent.areaMask, path)
                    || path.status != NavMeshPathStatus.PathComplete || !agent.SetDestination(destination.position))
                    continue;
                agent.speed = runSpeed;
                agent.stoppingDistance = 0.15f;
                agent.isStopped = false;
                repositionUntil = Time.time + repositionDuration;
                nextRepositionAt = Time.time + repositionCooldown;
                SetStage(Stage.Reposition);
                return true;
            }
            return false;
        }

        private bool TargetInRange(float range)
        {
            if (target == null) return false;
            Vector3 delta = target.transform.position - transform.position;
            delta.y = 0f;
            return Mathf.Abs(target.transform.position.y - transform.position.y) < 2.5f
                && delta.sqrMagnitude <= range * range;
        }

        private void StopMoving()
        {
            if (agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            agent.ResetPath();
        }

        private bool StageFinished(string stateName)
        {
            if (animator == null || animator.IsInTransition(0)) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("Base Layer." + stateName) && state.normalizedTime >= 1f;
        }

        private void Face(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(direction), 480f * Time.deltaTime);
        }

        private void SetStage(Stage stage, bool restart = false)
        {
            if (CurrentStage == stage && !restart) return;
            CurrentStage = stage;
            if (animator == null) return;
            string stateName = stage switch
            {
                Stage.Run => "run",
                Stage.Retreat => retreatResting ? "idle" : "run",
                Stage.Reposition => "run",
                Stage.Attack1 => "attack1",
                Stage.Attack2 => "attack2",
                Stage.Hit => "hit",
                Stage.Die => "die",
                _ => "idle"
            };
            if (restart) animator.Play("Base Layer." + stateName, 0, 0f);
            else animator.CrossFadeInFixedTime("Base Layer." + stateName, stage == Stage.Die ? 0.05f : 0.1f);
        }
    }
}
