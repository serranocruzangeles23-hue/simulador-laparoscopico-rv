using UnityEngine;

// Sonidos de TODO el simulador 
public class SonidosSim : MonoBehaviour
{
    public static bool activo = true;
    public static float volumen = 0.6f;

    [Header("Ajustes (en Play)")]
    public bool sonidos = true;
    [Range(0f, 1f)] public float volumenGeneral = 0.6f;

    static SonidosSim inst;
    AudioSource fuente, zumbido;
    AudioClip cOk, cError, cFin, cToque, cSoltar, cCorte, cZumbido;

    static SonidosSim I
    {
        get
        {
            if (inst == null)
            {
                GameObject g = new GameObject("SonidosSim");
                DontDestroyOnLoad(g);
                inst = g.AddComponent<SonidosSim>();
            }
            return inst;
        }
    }

    void Awake()
    {
        inst = this;
        sonidos = activo; volumenGeneral = volumen;
        fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false; fuente.spatialBlend = 0f;
        cOk = Tono("ok", 0.35f, t => (Mathf.Sin(2 * Mathf.PI * 880f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 1320f * t)) * Mathf.Exp(-t * 9f) * 0.7f);
        cError = Tono("error", 0.35f, t => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 160f * t)) * 0.4f * (t < 0.15f || t > 0.2f ? 1f : 0f) * Mathf.Exp(-t * 3f));
        cFin = Tono("fin", 0.75f, t =>
        {
            float f = t < 0.18f ? 660f : t < 0.36f ? 880f : 1320f;   // tres notas que suben
            float tl = t < 0.18f ? t : t < 0.36f ? t - 0.18f : t - 0.36f;
            return Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-tl * 6f) * 0.6f;
        });
        cToque = Tono("toque", 0.06f, t => Mathf.Sin(2 * Mathf.PI * 600f * t) * Mathf.Exp(-t * 70f) * 0.6f);
        cSoltar = Tono("soltar", 0.08f, t => Mathf.Sin(2 * Mathf.PI * 380f * t) * Mathf.Exp(-t * 50f) * 0.5f);
        cCorte = Tono("corte", 0.08f, t => (Random.value * 2f - 1f) * Mathf.Exp(-t * 60f) * 0.8f);
        cZumbido = Tono("zumbido", 0.5f, t => (Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 120f * t)) * 0.25f + (Random.value * 2f - 1f) * 0.35f) * 0.5f);
        zumbido = gameObject.AddComponent<AudioSource>();
        zumbido.playOnAwake = false; zumbido.loop = true; zumbido.spatialBlend = 0f; zumbido.clip = cZumbido;
    }

    void Update() { activo = sonidos; volumen = volumenGeneral; }

    // Cada vez que se da Play empieza con sonido (por si quedó apagado de antes)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void AlIniciar() { activo = true; volumen = 0.6f; inst = null; }

    static AudioClip Tono(string nombre, float seg, System.Func<float, float> f)
    {
        int hz = 22050, n = Mathf.CeilToInt(seg * hz);
        float[] d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)hz), -1f, 1f);
        AudioClip c = AudioClip.Create(nombre, n, 1, hz, false);
        c.SetData(d, 0);
        return c;
    }

    bool revisado;

    void Sonar(AudioClip c, float v)
    {
        if (!revisado)
        {
            revisado = true;
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                Camera cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
                if (cam != null) { cam.gameObject.AddComponent<AudioListener>(); Debug.Log("SonidosSim: agregué un AudioListener a la cámara."); }
            }
            if (AudioListener.volume < 0.01f) AudioListener.volume = 1f;
            AudioListener.pause = false;
            Debug.Log("SonidosSim: sonidos " + (activo ? "ENCENDIDOS" : "APAGADOS") + ", volumen " + volumen.ToString("F2"));
        }
        if (activo && c != null && fuente != null) fuente.PlayOneShot(c, Mathf.Max(volumen, 0.05f) * v);
    }

    public static void Ok() { I.Sonar(I.cOk, 1f); }
    public static void Error() { I.Sonar(I.cError, 1f); }
    public static void Completar() { I.Sonar(I.cFin, 1f); }
    public static void Toque() { I.Sonar(I.cToque, 0.7f); }
    public static void Soltar() { I.Sonar(I.cSoltar, 0.6f); }
    public static void Corte() { I.Sonar(I.cCorte, 0.8f); }

    // Zumbido del cauterizador (true = sonando)
    public static void Zumbido(bool on)
    {
        if (!on && inst == null) return;   
        AudioSource z = I.zumbido;
        z.volume = volumen * 0.5f;
        on = on && activo;
        if (on && !z.isPlaying) z.Play();
        else if (!on && z.isPlaying) z.Stop();
    }
}
