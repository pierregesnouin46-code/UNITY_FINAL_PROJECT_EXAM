using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace FinalProject.Combat
{
    /// <summary>NavMesh enemy: wait, patrol, pursue, attack, hurt, die.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyOrcWarrior : MonoBehaviour, IDamageable
    {
        public enum Stage { Wait, Patrol, Pursuit, Attack, Hurt, Die }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private PlayerController target;

        [Header("Patrol")]
        [SerializeField] private Transform[] patrolPoints;
        [Min(1f)] [SerializeField] private float patrolRadius = 5f;
        [Min(0.1f)] [SerializeField] private float patrolSpeed = 1.5f;

        [Header("Combat")]
        [Min(1f)] [SerializeField] private float maxHealth = 100f;
        [Min(0f)] [SerializeField] private float attackDamage = 15f;
        [Min(0.1f)] [SerializeField] private float detectionRange = 9f;
        [Min(0.1f)] [SerializeField] private float attackRange = 2.2f;
        [Min(0f)] [SerializeField] private float attackCooldown = 2.3f;
        [Min(0.1f)] [SerializeField] private float attackDuration = 1.2f;
        [Min(0.1f)] [SerializeField] private float hurtDuration = 0.55f;
        [Min(0f)] [SerializeField] private float chaseSpeed = 2.2f;

        [Header("Ragdoll")]
        [Min(0f)] [SerializeField] private float deathImpulse = 5f;

        public Stage CurrentStage { get; private set; } = Stage.Wait;
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;

        private CharacterController body;
        private NavMeshAgent agent;
        private LockOnTarget lockOn;
        private readonly EnemyAttackWindow attackWindow = new EnemyAttackWindow();
        private float stageStartedAt;
        private float nextAttackAt;
        private float nextPathUpdate;
        private int patrolIndex;
        private Vector3 spawnPosition;
        private bool attackLanded;
        private Vector3 visualStartPosition;
        private Quaternion visualStartRotation;
        private string currentAnimation;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            spawnPosition = transform.position;
            lockOn = GetComponent<LockOnTarget>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visualRoot == null && animator != null) visualRoot = animator.transform;
            if (target == null) target = FindAnyObjectByType<PlayerController>();
            Health = maxHealth;

            if (animator != null)
            {
                animator.applyRootMotion = false;
            }
            PlayAnimation("Idle1", 0f);
            if (GetComponent<EnemyHealthBar>() == null) gameObject.AddComponent<EnemyHealthBar>();

            if (visualRoot == null) return;
            visualStartPosition = visualRoot.localPosition;
            visualStartRotation = visualRoot.localRotation;
        }

        private void Start()
        {
            // The forest has no baked NavMesh. Build from its TerrainCollider only,
            // so decorative meshes that are not readable cannot enter the build.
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
            agent.radius = 0.45f;
            agent.height = 2f;
            agent.speed = patrolSpeed;
            agent.acceleration = 8f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = 0.3f;
            agent.updateRotation = false;

            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit start, 6f, NavMesh.AllAreas)
                || !agent.Warp(start.position))
            {
                Debug.LogWarning("[EnemyOrcWarrior] No walkable NavMesh near the enemy.", this);
                agent.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (CurrentStage == Stage.Die) return;
            if (CurrentStage != Stage.Attack && CurrentStage != Stage.Hurt)
            {
                string locomotion = agent != null && agent.isOnNavMesh && agent.velocity.sqrMagnitude > 0.01f
                    ? CurrentStage == Stage.Patrol ? "Walk" : CurrentStage == Stage.Pursuit ? "Run" : "Idle1"
                    : "Idle1";
                PlayAnimation(locomotion);
            }
            if (visualRoot == null) return;

            // A short backward recoil makes the hurt pose readable during combat.
            float recoil = 0f;
            if (CurrentStage == Stage.Hurt)
            {
                float progress = Mathf.Clamp01((Time.time - stageStartedAt) / hurtDuration);
                recoil = Mathf.Sin(progress * Mathf.PI);
            }
            visualRoot.localPosition = visualStartPosition + Vector3.back * (0.12f * recoil);
            visualRoot.localRotation = visualStartRotation * Quaternion.Euler(-16f * recoil, 0f, 0f);
        }

        private void Update()
        {
            if (CurrentStage == Stage.Die) return;
            if (target == null) target = FindAnyObjectByType<PlayerController>();

            if (CurrentStage == Stage.Hurt)
            {
                StopMoving();
                if (Time.time - stageStartedAt >= hurtDuration) ReturnToWait();
                return;
            }

            if (CurrentStage == Stage.Attack)
            {
                float elapsed = Time.time - stageStartedAt;
                attackWindow.Observe();
                if (!attackLanded && EnemyAttackWindow.ImpactReady(animator, currentAnimation, elapsed, attackDuration))
                {
                    attackLanded = true;
                    if (attackWindow.PlayerStayedStill && HitPlayer())
                        attackWindow.Freeze(EnemyAttackWindow.RemainingTime(animator, currentAnimation, elapsed, attackDuration));
                }
                if (EnemyAttackWindow.Finished(animator, currentAnimation, elapsed, attackDuration)) ReturnToWait();
                return;
            }

            float noticeRange = CurrentStage == Stage.Pursuit ? detectionRange * 1.5f : detectionRange;
            if (TargetInRange(noticeRange))
            {
                Face(target.transform.position - transform.position);
                if (TargetInRange(attackRange))
                {
                    StopMoving();
                    SetStage(Stage.Wait);
                    if (Time.time >= nextAttackAt) StartAttack();
                }
                else
                {
                    SetStage(Stage.Pursuit);
                    if (agent != null && agent.isOnNavMesh)
                    {
                        agent.isStopped = false;
                        agent.speed = chaseSpeed;
                        agent.stoppingDistance = attackRange * 0.8f;
                        if (Time.time >= nextPathUpdate)
                        {
                            if (NavMesh.SamplePosition(target.transform.position, out NavMeshHit destination, 3f, NavMesh.AllAreas))
                                agent.SetDestination(destination.position);
                            nextPathUpdate = Time.time + 0.2f;
                        }
                    }
                }
                return;
            }

            if (CurrentStage == Stage.Pursuit) ReturnToWait();
            if (CurrentStage == Stage.Wait) StartPatrol();
            if (CurrentStage == Stage.Patrol)
            {
                if (agent != null && agent.isOnNavMesh)
                {
                    Face(agent.desiredVelocity);
                    if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.25f)
                        ReturnToWait();
                }
            }
        }

        private void StartPatrol()
        {
            if (agent == null || !agent.isOnNavMesh) return;
            Vector3 point;
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                Transform waypoint = patrolPoints[patrolIndex++ % patrolPoints.Length];
                point = waypoint != null ? waypoint.position : spawnPosition;
            }
            else
            {
                Vector2 offset = Random.insideUnitCircle * patrolRadius;
                point = spawnPosition + new Vector3(offset.x, 0f, offset.y);
            }

            if (!NavMesh.SamplePosition(point, out NavMeshHit walkable, 3f, NavMesh.AllAreas))
            {
                return;
            }
            agent.speed = patrolSpeed;
            agent.stoppingDistance = 0.3f;
            agent.isStopped = false;
            if (agent.SetDestination(walkable.position)) SetStage(Stage.Patrol);
        }

        private void ReturnToWait()
        {
            StopMoving();
            SetStage(Stage.Wait);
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

        public void TakeHit(HitInfo hit)
        {
            if (CurrentStage == Stage.Die || hit.Damage <= 0f) return;
            Health = Mathf.Max(0f, Health - hit.Damage);
            if (Health <= 0f)
            {
                Die(hit);
                return;
            }

            if (CurrentStage == Stage.Attack) return;
            stageStartedAt = Time.time;
            SetStage(Stage.Hurt);
            StopMoving();
            PlayAnimation("Hit", 0.06f);
        }

        private void StartAttack()
        {
            SetStage(Stage.Attack);
            StopMoving();
            stageStartedAt = Time.time;
            nextAttackAt = Time.time + attackCooldown;
            attackLanded = false;
            attackWindow.Begin(target);
            int attack = Random.Range(0, 2);
            PlayAnimation(attack == 0 ? "Attack1" : "Attack2", 0.06f);
        }

        private bool HitPlayer()
        {
            if (!TargetInRange(attackRange + 0.35f)) return false;
            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (Vector3.Dot(transform.forward, direction.normalized) < 0.45f) return false;
            PlayerHealth playerHealth = target.GetComponent<PlayerHealth>();
            if (playerHealth == null) return false;
            float previousHealth = playerHealth.Health;
            playerHealth.TakeHit(new HitInfo { Damage = attackDamage, Source = gameObject });
            return playerHealth.Health < previousHealth;
        }

        private void Die(HitInfo killingHit)
        {
            SetStage(Stage.Die);
            StopMoving();
            if (visualRoot != null)
            {
                visualRoot.localPosition = visualStartPosition;
                visualRoot.localRotation = visualStartRotation;
            }
            PlayAnimation("Death", 0.05f);
            if (lockOn != null) lockOn.enabled = false;
            if (agent != null) agent.enabled = false;
            body.enabled = false;
            if (animator != null) StartCoroutine(FinishDeath(killingHit));
        }

        private IEnumerator FinishDeath(HitInfo killingHit)
        {
            yield return new WaitForSeconds(0.12f);
            killingHit.Force = Mathf.Max(deathImpulse, killingHit.Force);
            if (animator != null) EnemyRagdoll.Activate(animator, body, killingHit);
        }

        private bool TargetInRange(float range)
        {
            if (target == null) return false;
            Vector3 delta = target.transform.position - transform.position;
            delta.y = 0f;
            return Mathf.Abs(target.transform.position.y - transform.position.y) < 2.5f
                && delta.sqrMagnitude <= range * range;
        }

        private void SetStage(Stage stage)
        {
            if (CurrentStage == stage) return;
            CurrentStage = stage;
        }

        private void PlayAnimation(string state, float fade = 0.14f)
        {
            if (animator == null || currentAnimation == state) return;
            currentAnimation = state;
            string fullName = "Base Layer." + state;
            if (fade <= 0f) animator.Play(fullName, 0, 0f);
            else animator.CrossFadeInFixedTime(fullName, fade, 0);
        }
    }
}
