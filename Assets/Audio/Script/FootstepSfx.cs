using UnityEngine;
using FinalProject.PlayerCamera;

/// <summary>
/// Joue un bruit de pas tous les X mètres parcourus au sol.
/// La cadence s'adapte toute seule à la vitesse (marche, course...).
/// À placer sur le même GameObject que PlayerController.
/// </summary>
public class FootstepSfx : MonoBehaviour
{
    [Header("Références (auto-détectées si vides)")]
    [SerializeField] private PlayerController controller;
    [SerializeField] private PlayerTraversal traversal;

    [Header("Réglages")]
    [Tooltip("Distance (en mètres) entre deux pas. Plus petit = pas plus rapprochés.")]
    [SerializeField] private float distancePas = 1.6f;
    [Tooltip("Vitesse minimale (m/s) pour que les pas se déclenchent.")]
    [SerializeField] private float vitesseMin = 0.5f;
    [Tooltip("Au-delà de cette vitesse, on ignore (téléportation, portail...).")]
    [SerializeField] private float vitesseMax = 40f;

    private Vector3 dernierePosition;
    private float distanceCumulee;

    void Awake()
    {
        if (controller == null) controller = GetComponent<PlayerController>();
        if (traversal == null) traversal = GetComponent<PlayerTraversal>();
    }

    void Start()
    {
        dernierePosition = transform.position;
        distanceCumulee = distancePas * 0.5f;
    }

    void Update()
    {
        Vector3 delta = transform.position - dernierePosition;
        dernierePosition = transform.position;
        delta.y = 0f; // on ne compte que le déplacement horizontal

        float vitesse = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);

        bool auSol = controller == null || controller.IsGrounded;
        bool enDash = traversal != null && traversal.IsDashing;
        bool enMouvement = vitesse >= vitesseMin && vitesse <= vitesseMax;

        if (!auSol || enDash || !enMouvement)
        {
            // À l'arrêt : le prochain premier pas arrive vite après le départ
            distanceCumulee = Mathf.Max(distanceCumulee, distancePas * 0.5f);
            return;
        }

        distanceCumulee += delta.magnitude;
        if (distanceCumulee >= distancePas)
        {
            distanceCumulee = 0f;
            AudioManager.Joue(Sfx.Pas);
        }
    }
}