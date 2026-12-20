using FinalProject.PlayerCamera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace FinalProject.Combat
{
    /// <summary>Stationary until the player is noticed, then chases and attacks.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyCatfish : MonoBehaviour, IDamageable
    {
        public enum Stage { Idle, BattleIdle, Run, Attack, Hurt, Return, Die }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController controller;
        [SerializeField] private PlayerController target;

        [Header("Combat")]
        [Min(1f)] [SerializeField] private float maxHealth = 80f;
        [Min(0f)] [SerializeField] private float attackDamage = 12f;
        [Min(0.1f)] [SerializeField] private float detectionRange = 10f;
        [Min(0f)] [SerializeField] private float alertDuration = 0.4f;
        [Min(0.1f)] [SerializeField] private float attackRange = 2f;
        [Min(0.1f)] [SerializeField] private float runSpeed = 3f;
        [Min(0f)] [SerializeField] private float attackCooldown = 2f;
        [Min(0.1f)] [SerializeField] private float attackDuration = 1.2f;
        [Min(0.1f)] [SerializeField] private float hurtDuration = 0.55f;

        public Stage CurrentStage { get; private set; } = Stage.Idle;
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;

        private CharacterController body;
        private NavMeshAgent agent;
        private LockOnTarget lockOn;
        private readonly EnemyAttackWindow attackWindow = new EnemyAttackWindow();
        private float attackStartedAt;
        private float nextAttackAt;
        private float nextPathUpdate;
        private float alertUntil;
        private float hurtStartedAt;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private bool engaged;
        private bool attackLanded;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            homePosition = transform.position;
            homeRotation = transform.rotation;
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
            // Forest uses Terrain; Skyworld uses mesh islands. Build navigation from
            // the collider supporting this enemy so nearby scenery is not walkable.
            RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up,
                Vector3.down, body.height + 2f, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit ground = default;
            float nearest = float.PositiveInfinity;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < 0.5f
                    || hit.point.y > transform.position.y + 0.25f
                    || hit.distance >= nearest) continue;
                ground = hit;
                nearest = hit.distance;
            }
            if (ground.collider != null)
            {
                NavMeshSurface surface = ground.collider.GetComponent<NavMeshSurface>();
                if (surface == null) surface = ground.collider.gameObject.AddComponent<NavMeshSurface>();
                if (surface.navMeshData == null)
                {
                    surface.collectObjects = CollectObjects.Children;
                    surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                    surface.BuildNavMesh();
                }
            }

            agent = GetComponent<NavMeshAgent>();
            if (agent == null) agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = body.radius;
            agent.height = body.height;
            agent.speed = runSpeed;
            agent.acceleration = 10f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = attackRange * 0.8f;
            agent.updateRotation = false;

            if (ground.collider == null
                || !NavMesh.SamplePosition(ground.point, out NavMeshHit start, 1f, NavMesh.AllAreas)
                || Mathf.Abs(start.position.y - ground.point.y) > 0.5f
                || !agent.Warp(start.position))
            {
                Debug.LogWarning("[EnemyCatfish] No walkable NavMesh on the ground beneath this enemy.", this);
                agent.enabled = false;
            }
            else
            {
                homePosition = start.position;
                agent.isStopped = true;
            }
        }

        private void Update()
        {
            if (CurrentStage == Stage.Die) return;
            if (target == null) target = FindAnyObjectByType<PlayerController>();

            if (CurrentStage == Stage.Hurt)
            {
                if (Time.time - hurtStartedAt >= hurtDuration) SetStage(Stage.BattleIdle);
                else return;
            }

            if (CurrentStage == Stage.Attack)
            {
                float elapsed = Time.time - attackStartedAt;
                attackWindow.Observe();
                if (!attackLanded && EnemyAttackWindow.ImpactReady(animator, "attack1", elapsed, attackDuration))
                {
                    attackLanded = true;
                    if (attackWindow.PlayerStayedStill && HitPlayer())
                        attackWindow.Freeze(EnemyAttackWindow.RemainingTime(animator, "attack1", elapsed, attackDuration));
                }
                if (EnemyAttackWindow.Finished(animator, "attack1", elapsed, attackDuration))
                    SetStage(Stage.BattleIdle);
                return;
            }

            float noticeRange = engaged ? detectionRange * 1.5f : detectionRange;
            if (!TargetInRange(noticeRange))
            {
                engaged = false;
                ReturnHome();
                return;
            }
            if (!engaged)
            {
                engaged = true;
                alertUntil = Time.time + alertDuration;
                StopMoving();
                SetStage(Stage.BattleIdle);
            }
            if (Time.time < alertUntil)
            {
                Face(target.transform.position - transform.position);
                return;
            }
            if (TargetInRange(attackRange))
            {
                StopMoving();
                Face(target.transform.position - transform.position);
                if (Time.time >= nextAttackAt) StartAttack();
                else SetStage(Stage.BattleIdle);
                return;
            }

            SetStage(Stage.Run);
            if (agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = false;
            agent.stoppingDistance = attackRange * 0.8f;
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
            // The supplied FBX idle and run clips are not marked to loop.
            if (animator == null || animator.IsInTransition(0) || CurrentStage == Stage.Attack
                || CurrentStage == Stage.Hurt || CurrentStage == Stage.Die)
                return;
            string stateName = "Base Layer." + (CurrentStage switch
            {
                Stage.BattleIdle => "battleidle",
                Stage.Run => "run",
                Stage.Return => "run",
                _ => "idle"
            });
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName(stateName) && state.normalizedTime >= 1f)
                animator.Play(stateName, 0, 0f);
        }

        public void TakeHit(HitInfo hit)
        {
            if (CurrentStage == Stage.Die || hit.Damage <= 0f) return;
            Health = Mathf.Max(0f, Health - hit.Damage);
            if (Health <= 0f)
            {
                SetStage(Stage.Die);
                StopMoving();
                if (agent != null) agent.enabled = false;
                if (lockOn != null) lockOn.enabled = false;
                body.enabled = false;
                EnemyRagdoll.Activate(animator, body, hit);
                return;
            }
            engaged = true;
            if (CurrentStage == Stage.Attack) return;
            alertUntil = Time.time + alertDuration;
            StopMoving();
            hurtStartedAt = Time.time;
            SetStage(Stage.Hurt);
        }

        private void StartAttack()
        {
            StopMoving();
            attackStartedAt = Time.time;
            nextAttackAt = Time.time + attackCooldown;
            attackLanded = false;
            attackWindow.Begin(target);
            SetStage(Stage.Attack);
        }

        private void ReturnHome()
        {
            if (Vector3.Distance(transform.position, homePosition) <= 0.4f)
            {
                StopMoving();
                transform.rotation = homeRotation;
                SetStage(Stage.Idle);
                return;
            }
            if (agent == null || !agent.isOnNavMesh)
            {
                SetStage(Stage.Idle);
                return;
            }
            if (CurrentStage != Stage.Return)
            {
                agent.stoppingDistance = 0.2f;
                agent.isStopped = false;
                if (!NavMesh.SamplePosition(homePosition, out NavMeshHit home, 2f, NavMesh.AllAreas)
                    || !agent.SetDestination(home.position))
                {
                    StopMoving();
                    SetStage(Stage.Idle);
                    return;
                }
                SetStage(Stage.Return);
                return;
            }
            Face(agent.desiredVelocity);
        }

        private bool HitPlayer()
        {
            if (!TargetInRange(attackRange + 0.35f)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (Vector3.Dot(transform.forward, direction.normalized) < 0.45f) return false;
            PlayerHealth health = target.GetComponent<PlayerHealth>();
            if (health == null) return false;
            float previousHealth = health.Health;
            health.TakeHit(new HitInfo { Damage = attackDamage, Source = gameObject });
            return health.Health < previousHealth;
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

        private void Face(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(direction), 480f * Time.deltaTime);
        }

        private void SetStage(Stage stage)
        {
            if (CurrentStage == stage) return;
            CurrentStage = stage;
            if (animator == null) return;
            string stateName = stage switch
            {
                Stage.BattleIdle => "battleidle",
                Stage.Run => "run",
                Stage.Attack => "attack1",
                Stage.Hurt => "hit",
                Stage.Return => "run",
                Stage.Die => "die",
                _ => "idle"
            };
            animator.CrossFadeInFixedTime("Base Layer." + stateName, stage == Stage.Die ? 0.05f : 0.1f);
        }
    }
}
