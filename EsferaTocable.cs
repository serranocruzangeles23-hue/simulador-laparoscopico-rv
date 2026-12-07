using UnityEngine;

// Esfera que se pone VERDE cuando la pinza la toca.
public class EsferaTocable : MonoBehaviour
{
    public Color colorNormal = new Color(0.05f, 0.35f, 0.35f);
    public Color colorTocada = new Color(0.3f, 1f, 0.3f);
    public Color colorSiguiente = new Color(1f, 0.85f, 0.2f);
    public Color colorError = new Color(1f, 0.1f, 0.1f);
    public float brilloTocada = 2f;

    public bool Tocada { get; private set; }

    // Los llena TareaEsferas (si no hay tarea, cualquier esfera se puede tocar)
    public System.Func<EsferaTocable, bool> puedeTocarse;
    public System.Action<EsferaTocable, bool> alIntentar;

    Material mat;
    bool resaltada;
    float tError = -10f;

    Material M
    {
        get { if (mat == null) mat = GetComponent<Renderer>().material; return mat; }
    }

    void Start()
    {
        Reiniciar();
    }

    void OnTriggerEnter(Collider other)
    {
        if (Tocada || other.GetComponentInParent<PinzaAgarre>() == null) return;

        bool ok = puedeTocarse == null || puedeTocarse(this);
        if (ok)
        {
            Tocada = true;
            alIntentar?.Invoke(this, true);
        }
        else if (Time.time - tError > 0.6f)   // evita contar el mismo toque dos veces
        {
            tError = Time.time;
            alIntentar?.Invoke(this, false);
        }
    }

    void Update()
    {
        Color c, emision;
        if (Tocada)
        {
            c = colorTocada; emision = colorTocada * brilloTocada;
        }
        else if (Time.time - tError < 0.5f)
        {
            c = colorError; emision = colorError * 2f;
        }
        else if (resaltada)
        {
            float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
            c = Color.Lerp(colorNormal, colorSiguiente, p); emision = colorSiguiente * (0.5f + 1.5f * p);
        }
        else
        {
            c = colorNormal; emision = Color.black;
        }

        M.color = c;
        if (emision.maxColorComponent > 0.001f) M.EnableKeyword("_EMISSION"); else M.DisableKeyword("_EMISSION");
        M.SetColor("_EmissionColor", emision);
    }

    public void Resaltar(bool r) { resaltada = r; }

    public void Reiniciar()
    {
        Tocada = false;
        tError = -10f;
    }
}
