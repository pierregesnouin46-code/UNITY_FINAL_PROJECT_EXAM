using FinalProject.PlayerCamera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace FinalProject.Combat
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyWolfBoss : MonoBehaviour, IDamageable
    {
        public enum Stage { Idle, Patrol, Run, Attack1, Attack2, Attack3, Hit, Die }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController controller;
        [SerializeField] private PlayerController target;

        [Header("Patrol")]
        [Min(2f)] [SerializeField] private float patrolRadius = 5f;
        [Min(0.1f)] [SerializeField] private float walkSpeed = 1.8f;
        [Min(0f)] [SerializeField] private float idlePause = 1.5f;

        [Header("Combat")]
        [Min(1f)] [SerializeField] private float maxHealth = 240f;
        [Min(0f)] [SerializeField] private float attackDamage = 22f;
        [Min(0.1f)] [SerializeField] private float detectionRange = 13f;
        [Min(0.1f)] [SerializeField] private float attackRange = 2.4f;
        [Min(0.1f)] [SerializeField] private float runSpeed = 4.2f;
        [Min(0f)] [SerializeField] private float attackCooldown = 1.7f;
        [Range(0f, 1f)] [SerializeField] private float attackHitPoint = EnemyAttackWindow.ImpactFraction;

        public Stage CurrentStage { get; private set; } = Stage.Idle;
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;

        private CharacterController body;
        private NavMeshAgent agent;
        private LockOnTarget lockOn;
        private Vector3 homePosition;
        private float nextPatrolAt;
        private float nextAttackAt;
        private float nextPathUpdate;
        private float attackStartedAt;
        private float attackDuration;
        private int nextAttackIndex;
        private bool engaged;
        private bool attackLanded;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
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
            Terrain terrain = Terrain.activeTerrain;
            Vector3 startPoint = transform.position;
            float sampleDistance = 3f;
            bool hasGround = terrain != null;
            if (terrain != null)
            {
                NavMeshSurface surface = terrain.GetComponent<NavMeshSurface>();
                if (surface == null) surface = terrain.gameObject.AddComponent<NavMeshSurface>();
                if (surface.navMeshData == null)
                {
                    surface.collectObjects = CollectObjects.Children;
                    surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                    surface.BuildNavMesh();
                }
                Vector3 local = startPoint - terrain.transform.position;
                if (local.x >= 0f && local.z >= 0f && local.x <= terrain.terrainData.size.x
                    && local.z <= terrain.terrainData.size.z)
                    startPoint.y = terrain.SampleHeight(startPoint) + terrain.transform.position.y;
            }
            else
            {
                // Skyworld has mesh islands instead of Terrain. Build navigation from
                // the collider actually supporting this wolf, not from nearby scenery.
                RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up,
                    Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore);
                RaycastHit ground = default;
                float closest = float.MaxValue;
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < 0.5f
                        || hit.point.y > transform.position.y + 0.25f
                        || hit.distance >= closest) continue;
                    ground = hit;
                    closest = hit.distance;
                }
                if (ground.collider != null)
                {
                    hasGround = true;
                    NavMeshSurface surface = ground.collider.GetComponent<NavMeshSurface>();
                    if (surface == null) surface = ground.collider.gameObject.AddComponent<NavMeshSurface>();
                    if (surface.navMeshData == null)
                    {
                        surface.collectObjects = CollectObjects.Children;
                        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                        surface.BuildNavMesh();
                    }
                    startPoint = ground.point;
                    sampleDistance = 1f;
                }
            }

            agent = GetComponent<NavMeshAgent>();
            if (agent == null) agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = body.radius;
            agent.height = body.height;
            agent.speed = walkSpeed;
            agent.acceleration = 10f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = 0.3f;
            agent.updateRotation = false;
            agent.updatePosition = true;

            if (!hasGround || !NavMesh.SamplePosition(startPoint, out NavMeshHit start, sampleDistance, NavMesh.AllAreas)
                || (terrain == null && Mathf.Abs(start.position.y - startPoint.y) > 0.5f)
                || !agent.Warp(start.position))
            {
                Debug.LogWarning("[EnemyWolfBoss] No walkable NavMesh on the ground beneath this enemy.", this);
                agent.enabled = false;
            }
            homePosition = transform.position;
            nextPatrolAt = Time.time + idlePause;
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
        }

        private void Update()
        {
            if (CurrentStage == Stage.Die) return;
            if (target == null) target = FindAnyObjectByType<PlayerController>();

            if (CurrentStage == Stage.Hit)
            {
                if (!AnimationFinished("hit")) return;
                SetStage(Stage.Idle);
            }
            if (CurrentStage == Stage.Attack1 || CurrentStage == Stage.Attack2 || CurrentStage == Stage.Attack3)
            {
                string name = CurrentStage == Stage.Attack1 ? "attack1"
                    : CurrentStage == Stage.Attack2 ? "attack2" : "attack3";
                float elapsed = Time.time - attackStartedAt;
                if (PlayerInAttackArc()) target.FreezeMovement(
                    EnemyAttackWindow.RemainingTime(animator, name, elapsed, attackDuration));
                if (animator == null || animator.IsInTransition(0)) return;
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                if (!state.IsName("Base Layer." + name)) return;
                if (!attackLanded && state.normalizedTime >= attackHitPoint)
                {
                    attackLanded = true;
                    HitPlayer();
                }
                if (state.normalizedTime >= 1f)
                {
                    nextAttackAt = Time.time + attackCooldown;
                    SetStage(Stage.Idle);
                }
                return;
            }

            if (!engaged && TargetInRange(detectionRange)) engaged = true;
            if (engaged && target != null)
            {
                if (TargetInRange(attackRange))
                {
                    StopMoving();
                    Face(target.transform.position - transform.position);
                    if (Time.time >= nextAttackAt && PlayerInAttackArc()) StartAttack();
                    else SetStage(Stage.Idle);
                    return;
                }

                SetStage(Stage.Run);
                if (agent == null || !agent.isOnNavMesh) return;
                agent.isStopped = false;
                agent.speed = runSpeed;
                agent.stoppingDistance = attackRange * 0.8f;
                if (Time.time >= nextPathUpdate)
                {
                    if (NavMesh.SamplePosition(target.transform.position, out NavMeshHit destination, 3f, NavMesh.AllAreas))
                        agent.SetDestination(destination.position);
                    nextPathUpdate = Time.time + 0.2f;
                }
                Face(agent.desiredVelocity);
                return;
            }

            if (engaged) { StopMoving(); SetStage(Stage.Idle); return; }
            if (CurrentStage == Stage.Patrol)
            {
                if (agent != null && agent.isOnNavMesh)
                {
                    Face(agent.desiredVelocity);
                    if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.2f)
                    {
                        StopMoving();
                        SetStage(Stage.Idle);
                        nextPatrolAt = Time.time + idlePause;
                    }
                }
            }
            else if (CurrentStage == Stage.Idle && Time.time >= nextPatrolAt) StartPatrol();
        }

        private void StartPatrol()
        {
            nextPatrolAt = Time.time + idlePause;
            if (agent == null || !agent.isOnNavMesh) return;
            Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(1.5f, patrolRadius);
            Vector3 point = homePosition + new Vector3(offset.x, 0f, offset.y);
            if (!NavMesh.SamplePosition(point, out NavMeshHit destination, 3f, NavMesh.AllAreas)) return;
            agent.speed = walkSpeed;
            agent.stoppingDistance = 0.3f;
            agent.isStopped = false;
            if (agent.SetDestination(destination.position)) SetStage(Stage.Patrol);
            else StopMoving();
        }

        private void StartAttack()
        {
            if (!PlayerInAttackArc()) return;
            StopMoving();
            Stage attack = nextAttackIndex == 0 ? Stage.Attack1
                : nextAttackIndex == 1 ? Stage.Attack2 : Stage.Attack3;
            nextAttackIndex = (nextAttackIndex + 1) % 3;
            attackLanded = false;
            string name = attack == Stage.Attack1 ? "attack1" : attack == Stage.Attack2 ? "attack2" : "attack3";
            attackStartedAt = Time.time;
            attackDuration = AttackClipDuration(name);
            SetStage(attack);
            AudioManager.Joue(Sfx.WolfAttack);
            target.FreezeMovement(attackDuration);
        }

        private float AttackClipDuration(string attackName)
        {
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (clip != null && clip.name.IndexOf(attackName,
                        System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return Mathf.Max(0.1f, clip.length);
                }
            }
            return 1f;
        }

        public void TakeHit(HitInfo hit)
        {
            if (CurrentStage == Stage.Die || hit.Damage <= 0f) return;
            Health = Mathf.Max(0f, Health - hit.Damage);
            AudioManager.Joue(Sfx.WolfDamage);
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
            if (CurrentStage == Stage.Attack1 || CurrentStage == Stage.Attack2 || CurrentStage == Stage.Attack3)
                return;
            StopMoving();
            nextAttackAt = Time.time + attackCooldown;
            SetStage(Stage.Hit, true);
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
            if (!TargetInRange(attackRange + 0.35f)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            return direction.sqrMagnitude <= 0.001f
                || Vector3.Dot(transform.forward, direction.normalized) >= 0.45f;
        }

        private bool TargetInRange(float range)
        {
            if (target == null) return false;
            Vector3 delta = target.transform.position - transform.position;
            delta.y = 0f;
            return Mathf.Abs(target.transform.position.y - transform.position.y) < 3f
                && delta.sqrMagnitude <= range * range;
        }

        private bool AnimationFinished(string name)
        {
            if (animator == null || animator.IsInTransition(0)) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("Base Layer." + name) && state.normalizedTime >= 1f;
        }

        private void StopMoving()
        {
            if (agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            agent.ResetPath();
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
            string name = stage switch
            {
                Stage.Patrol => "walk",
                Stage.Run => "run",
                Stage.Attack1 => "attack1",
                Stage.Attack2 => "attack2",
                Stage.Attack3 => "attack3",
                Stage.Hit => "hit",
                Stage.Die => "die",
                _ => "idle"
            };
            if (restart) animator.Play("Base Layer." + name, 0, 0f);
            else animator.CrossFadeInFixedTime("Base Layer." + name, stage == Stage.Die ? 0.05f : 0.1f);
        }

        private void LateUpdate()
        {
            if (animator == null || animator.IsInTransition(0)
                || (CurrentStage != Stage.Idle && CurrentStage != Stage.Patrol && CurrentStage != Stage.Run)) return;
            string name = CurrentStage == Stage.Patrol ? "walk" : CurrentStage == Stage.Run ? "run" : "idle";
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName("Base Layer." + name) && state.normalizedTime >= 1f)
                animator.Play("Base Layer." + name, 0, 0f);
        }
    }
}
