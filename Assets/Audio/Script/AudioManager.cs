using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Liste des effets sonores. Ajoute-en autant que tu veux.
public enum Sfx
{
    Attaque1,
    Attaque2,
    Attaque3,
    Ultime,
    UltimeImpact,
    Dash,
    Saut,
    DoubleSaut,
    DegatsRecus,
    Pas,
    CristalActive,
    Tir,
    StoneDoor,
    Levier,
    Rune,
    Bridge,
    WolfDamage,
    WolfAttack,
    LizardAttack,
    LizardDamage,
    BoarDamage,
    BoarAttack,
    Portail
}

[System.Serializable]
public class SfxEntry
{
    public Sfx id;
    [Tooltip("Plusieurs clips = un clip au hasard à chaque fois (moins répétitif)")]
    public AudioClip[] clips;
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0f, 0.3f)] public float variationPitch = 0.05f;
}

[System.Serializable]
public class MusiqueScene
{
    [Tooltip("Nom exact de la scène (celui de Build Settings)")]
    public string nomScene;
    public AudioClip musique;
    [Range(0f, 1f)] public float volume = 0.5f;
}

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Effets sonores")]
    public List<SfxEntry> effets = new List<SfxEntry>();
    [Range(0f, 1f)] public float volumeSfx = 1f;
    public int nombreDeSourcesSfx = 8;

    [Header("Diagnostic")]
    public bool logs = true;

    [Header("Musiques par scène")]
    public List<MusiqueScene> musiques = new List<MusiqueScene>();
    [Range(0f, 1f)] public float volumeMusique = 1f;
    public float dureeFondu = 1.5f;

    private Dictionary<Sfx, SfxEntry> dico = new Dictionary<Sfx, SfxEntry>();
    private AudioSource[] sourcesSfx;
    private int indexSfx;

    private AudioSource[] sourcesMusique = new AudioSource[2];
    private int musiqueActive;
    private Coroutine fonduEnCours;

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        foreach (var e in effets)
        {
            if (dico.ContainsKey(e.id))
                Debug.LogWarning("AudioManager : l'ID " + e.id + " est utilisé plusieurs fois dans la liste Effets ! Seule la dernière entrée sera prise en compte.");
            if (e.clips == null || e.clips.Length == 0)
                Debug.LogWarning("AudioManager : l'entrée " + e.id + " n'a aucun clip.");
            if (e.volume <= 0f)
                Debug.LogWarning("AudioManager : l'entrée " + e.id + " a un volume à 0.");
            dico[e.id] = e;
        }
        if (volumeSfx <= 0f)
            Debug.LogWarning("AudioManager : Volume Sfx est à 0 dans l'inspecteur.");

        // Petit pool de sources pour pouvoir jouer plusieurs sons en même temps
        sourcesSfx = new AudioSource[nombreDeSourcesSfx];
        for (int i = 0; i < sourcesSfx.Length; i++)
        {
            sourcesSfx[i] = gameObject.AddComponent<AudioSource>();
            sourcesSfx[i].playOnAwake = false;
        }

        // Deux sources de musique pour faire un fondu enchaîné entre niveaux
        for (int i = 0; i < 2; i++)
        {
            sourcesMusique[i] = gameObject.AddComponent<AudioSource>();
            sourcesMusique[i].loop = true;
            sourcesMusique[i].playOnAwake = false;
            sourcesMusique[i].volume = 0f;
        }
    }

    void OnEnable()  { SceneManager.sceneLoaded += SurChargementScene; }
    void OnDisable() { SceneManager.sceneLoaded -= SurChargementScene; }

    void Start()
    {
        // Pour la toute première scène (sceneLoaded est déjà passé)
        JouerMusiqueDeLaScene(SceneManager.GetActiveScene().name);
    }

    void SurChargementScene(Scene scene, LoadSceneMode mode)
    {
        JouerMusiqueDeLaScene(scene.name);
    }

    // ---------- EFFETS SONORES ----------

    // Appel pratique depuis n'importe où, sans risque d'erreur si l'AudioManager est absent
    // (par exemple quand tu testes directement une scène dans l'éditeur).
    public static void Joue(Sfx id)
    {
        if (Instance == null)
        {
            Debug.LogWarning("AudioManager.Joue(" + id + ") appelé mais aucun AudioManager n'existe dans la scène.");
            return;
        }
        Instance.JouerSfx(id);
    }

    public void JouerSfx(Sfx id)
    {
        if (!dico.TryGetValue(id, out SfxEntry e) || e.clips == null || e.clips.Length == 0)
        {
            Debug.LogWarning("AudioManager : aucun son assigné pour " + id);
            return;
        }

        AudioClip clip = e.clips[Random.Range(0, e.clips.Length)];
        AudioSource src = sourcesSfx[indexSfx];
        indexSfx = (indexSfx + 1) % sourcesSfx.Length;

        if (logs) Debug.Log("AudioManager : " + id + " | frame " + Time.frameCount + " | clip : " + clip.name);

        src.pitch = 1f + Random.Range(-e.variationPitch, e.variationPitch);
        src.PlayOneShot(clip, e.volume * volumeSfx);
    }

    // ---------- MUSIQUE ----------

    void JouerMusiqueDeLaScene(string nomScene)
    {
        foreach (var m in musiques)
        {
            if (m.nomScene == nomScene)
            {
                ChangerMusique(m.musique, m.volume);
                return;
            }
        }
    }

    public void ChangerMusique(AudioClip nouvelle, float volume)
    {
        if (nouvelle == null) return;

        // Si c'est déjà la bonne musique, on ne la relance pas
        AudioSource actuelle = sourcesMusique[musiqueActive];
        if (actuelle.clip == nouvelle && actuelle.isPlaying) return;

        if (fonduEnCours != null) StopCoroutine(fonduEnCours);
        fonduEnCours = StartCoroutine(Fondu(nouvelle, volume * volumeMusique));
    }

    IEnumerator Fondu(AudioClip nouvelle, float volumeCible)
    {
        AudioSource ancienne = sourcesMusique[musiqueActive];
        musiqueActive = 1 - musiqueActive;
        AudioSource suivante = sourcesMusique[musiqueActive];

        suivante.clip = nouvelle;
        suivante.volume = 0f;
        suivante.Play();

        float volumeDepart = ancienne.volume;
        float t = 0f;
        while (t < dureeFondu)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dureeFondu);
            ancienne.volume = Mathf.Lerp(volumeDepart, 0f, k);
            suivante.volume = Mathf.Lerp(0f, volumeCible, k);
            yield return null;
        }

        ancienne.Stop();
        ancienne.volume = 0f;
        suivante.volume = volumeCible;
        fonduEnCours = null;
    }
}