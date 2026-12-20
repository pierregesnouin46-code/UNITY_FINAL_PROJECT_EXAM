using FinalProject.PlayerCamera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace FinalProject.Combat
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyWildBoar : MonoBehaviour, IDamageable
    {
        public enum Stage { Idle, Run, Attack, Hurt, Return, Retreat, Die }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController controller;
        [SerializeField] private PlayerController target;

        [Header("Combat")]
        [Min(1f)] [SerializeField] private float maxHealth = 70f;
        [Min(0f)] [SerializeField] private float attackDamage = 14f;
        [Min(0.1f)] [SerializeField] private float detectionRange = 11f;
        [Min(0.1f)] [SerializeField] private float attackRange = 1.8f;
        [Min(0.1f)] [SerializeField] private float runSpeed = 3.5f;
        [Min(0f)] [SerializeField] private float attackCooldown = 2f;
        [Min(0.1f)] [SerializeField] private float attackDuration = 1.5f;
        [Min(0.1f)] [SerializeField] private float hurtDuration = 1f;
        [Range(0f, 1f)] [SerializeField] private float retreatHealthFraction = 0.3f;
        [Min(0.1f)] [SerializeField] private float retreatHealPerSecond = 8f;

        public Stage CurrentStage { get; private set; } = Stage.Idle;
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;

        private CharacterController body;
        private NavMeshAgent agent;
        private LockOnTarget lockOn;
        private readonly EnemyAttackWindow attackWindow = new EnemyAttackWindow();
        private float attackStartedAt;
        private float hurtStartedAt;
        private float nextAttackAt;
        private float nextPathUpdate;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private bool engaged;
        private bool attackLanded;
        private bool retreatResting;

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
                animator.Play("Base Layer.Idle", 0, 0f);
            }
            if (target == null) target = FindAnyObjectByType<PlayerController>();
            if (GetComponent<EnemyHealthBar>() == null) gameObject.AddComponent<EnemyHealthBar>();
            Health = maxHealth;
        }

        private void Start()
        {
            // Collect just the Terrain collider, avoiding unreadable decoration meshes.
            if (!NavMesh.SamplePosition(transform.position, out _, 2f, NavMesh.AllAreas))
            {
                Terrain terrain = Terrain.activeTerrain;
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

            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit start, 6f, NavMesh.AllAreas)
                || !agent.Warp(start.position))
            {
                Debug.LogWarning("[EnemyWildBoar] No walkable NavMesh near this enemy.", this);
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
            if (CurrentStage == Stage.Retreat)
            {
                Health = Mathf.Min(maxHealth, Health + retreatHealPerSecond * Time.deltaTime);
                if (Health >= maxHealth * 0.5f)
                {
                    retreatResting = false;
                    StopMoving();
                    if (agent != null) agent.speed = runSpeed;
                    nextAttackAt = Time.time;
                    nextPathUpdate = 0f;
                    SetStage(Stage.Idle);
                }
                else
                {
                    RetreatFromPlayer();
                    return;
                }
            }

            if (CurrentStage != Stage.Attack && engaged
                && Health < maxHealth * retreatHealthFraction)
            {
                BeginRetreat();
                return;
            }

            if (CurrentStage == Stage.Hurt)
            {
                if (Time.time - hurtStartedAt >= hurtDuration) SetStage(Stage.Idle);
                else return;
            }
            if (CurrentStage == Stage.Attack)
            {
                float elapsed = Time.time - attackStartedAt;
                attackWindow.Observe();
                if (!attackLanded && EnemyAttackWindow.ImpactReady(animator, "Attack_Bite_Forward_Lunge_Tear", elapsed, attackDuration))
                {
                    attackLanded = true;
                    if (attackWindow.PlayerStayedStill && HitPlayer())
                        attackWindow.Freeze(EnemyAttackWindow.RemainingTime(animator, "Attack_Bite_Forward_Lunge_Tear", elapsed, attackDuration));
                }
                if (EnemyAttackWindow.Finished(animator, "Attack_Bite_Forward_Lunge_Tear", elapsed, attackDuration))
                    SetStage(Stage.Idle);
                return;
            }

            float noticeRange = engaged ? detectionRange * 1.5f : detectionRange;
            if (!TargetInRange(noticeRange))
            {
                engaged = false;
                ReturnHome();
                return;
            }
            engaged = true;

            if (TargetInRange(attackRange))
            {
                StopMoving();
                Face(target.transform.position - transform.position);
                if (Time.time >= nextAttackAt) StartAttack();
                else SetStage(Stage.Idle);
                return;
            }

            if (CurrentStage == Stage.Return) nextPathUpdate = 0f;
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

        public void TakeHit(HitInfo hit)
        {
            if (CurrentStage == Stage.Die || hit.Damage <= 0f) return;
            Health = Mathf.Max(0f, Health - hit.Damage);
            AudioManager.Joue(Sfx.BoarDamage);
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
            if (CurrentStage == Stage.Attack) return;
            if (CurrentStage == Stage.Retreat) return;
            StopMoving();
            hurtStartedAt = Time.time;
            SetStage(Stage.Hurt);
        }

        private void BeginRetreat()
        {
            retreatResting = false;
            nextPathUpdate = 0f;
            StopMoving();
            SetStage(Stage.Retreat);
            RetreatFromPlayer();
        }

        private void StartAttack()
        {
            StopMoving();
            attackStartedAt = Time.time;
            nextAttackAt = Time.time + attackCooldown;
            attackLanded = false;
            attackWindow.Begin(target);
            SetStage(Stage.Attack);
            AudioManager.Joue(Sfx.BoarAttack);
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

        private void RetreatFromPlayer()
        {
            if (target == null || agent == null || !agent.isOnNavMesh)
            {
                RestDuringRetreat();
                return;
            }
            if (Time.time >= nextPathUpdate
                || (agent.hasPath && !agent.pathPending
                    && agent.remainingDistance <= agent.stoppingDistance + 0.15f))
            {
                bool stillMoving = !agent.isStopped && (agent.pathPending ||
                    (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.15f));
                if (EnemyRetreatNavigation.SetNextDestination(agent, transform, target.transform, runSpeed * 1.15f))
                {
                    if (retreatResting)
                    {
                        retreatResting = false;
                        if (animator != null) animator.CrossFadeInFixedTime("Base Layer.Run", 0.1f);
                    }
                }
                else if (!stillMoving) RestDuringRetreat();
                nextPathUpdate = Time.time + 0.4f;
            }
            if (!retreatResting) Face(agent.desiredVelocity);
        }

        private void RestDuringRetreat()
        {
            StopMoving();
            if (retreatResting) return;
            retreatResting = true;
            if (animator != null) animator.CrossFadeInFixedTime("Base Layer.Idle", 0.1f);
        }

        private bool HitPlayer()
        {
            if (!TargetInRange(attackRange + 0.4f)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (Vector3.Dot(transform.forward, direction.normalized) < 0.4f) return false;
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
                Stage.Run => "Run",
                Stage.Return => "Run",
                Stage.Retreat => retreatResting ? "Idle" : "Run",
                Stage.Attack => "Attack_Bite_Forward_Lunge_Tear",
                Stage.Hurt => "Get_Hit",
                Stage.Die => "Dying",
                _ => "Idle"
            };
            animator.CrossFadeInFixedTime("Base Layer." + stateName, stage == Stage.Die ? 0.05f : 0.1f);
        }
    }
}
