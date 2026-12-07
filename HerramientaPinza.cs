using UnityEngine;
using System.Collections.Generic;

// Cambia el INSTRUMENTO de una pinza: Agarre, Tijera o Cauterizador.
//   Agarre       = toma objetos (como siempre)
//   Tijera       = corta al CERRAR la pinza (tejido, vasos, conductos)
//   Cauterizador = gancho; al CERRAR la pinza se "enciende" (energía) y quema / sella lo que toca
// Teclas: C = cambiar instrumento de la pinza IZQUIERDA, M = de la DERECHA
[DefaultExecutionOrder(50)]
public class HerramientaPinza : MonoBehaviour
{
    public enum Tipo { Agarre, Tijera, Cauterizador }
    public static readonly List<HerramientaPinza> Todas = new List<HerramientaPinza>();
    public static readonly string[] Nombres = { "Pinza de agarre", "Tijera", "Cauterizador" };

    public Tipo tipo = Tipo.Agarre;
    public KeyCode teclaCambiar = KeyCode.None;   // si lo dejas en None: izquierda V, derecha M

    [Header("Ajustes")]
    [Range(0, 1)] public float umbralEnergia = 0.3f;   // qué tanto cerrar para encender el cauterizador
    public float cadaCuantoQuemaTejido = 0.12f;

    // Lo leen otros scripts (EntornoCirugia)
    public bool Energizado { get; private set; }        // cauterizador encendido
    public bool CorteTijeraEsteFrame { get; private set; }
    public string Lado { get; private set; } = "";
    public PinzaAgarre Pinza { get { return pz; } }

    PinzaAgarre pz;
    TijeraCorte tijera;
    Transform punta;
    readonly List<Renderer> mandibulas = new List<Renderer>();
    readonly List<Color> coloresMandibula = new List<Color>();
    GameObject gancho;
    Renderer puntaGancho;
    float largoPunta = 0.02f;
    Tipo tipoAplicado = (Tipo)(-1);
    bool listaTijera = true;
    float tQuema;

    void OnEnable() { if (!Todas.Contains(this)) Todas.Add(this); }
    void OnDisable() { Todas.Remove(this); }

    void Start()
    {
        pz = GetComponent<PinzaAgarre>();
        tijera = GetComponent<TijeraCorte>();
        if (pz != null && pz.puntoAgarre != null) punta = pz.puntoAgarre;
        if (punta == null)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "PuntoAgarre") { punta = t; break; }
        if (punta == null) punta = transform;

        // Mandíbulas (para esconderlas con el gancho y pintarlas de plateado con la tijera)
        if (pz != null)
            foreach (Transform b in new[] { pz.bisagraSup, pz.bisagraInf })
                if (b != null)
                    foreach (Renderer r in b.GetComponentsInChildren<Renderer>())
                    {
                        mandibulas.Add(r);
                        coloresMandibula.Add(r.material.color);
                    }

        // Tamaño de las puntas nuevas = tamaño de las mandíbulas
        if (mandibulas.Count > 0)
        {
            Bounds bb = mandibulas[0].bounds;
            foreach (Renderer r in mandibulas) bb.Encapsulate(r.bounds);
            largoPunta = Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z));
        }
        largoPunta = Mathf.Max(largoPunta, 0.005f);

        CrearPuntas();
        AsignarLadoYTecla();
        Aplicar();
    }

    void AsignarLadoYTecla()
    {
        // La pinza más a la izquierda (en X) es la IZQUIERDA
        int menores = 0, total = 0;
        foreach (HerramientaPinza h in FindObjectsByType<HerramientaPinza>(FindObjectsSortMode.None))
        {
            total++;
            if (h != this && h.transform.position.x < transform.position.x) menores++;
        }
        bool izquierda = menores == 0;
        Lado = total > 1 ? (izquierda ? "IZQ" : "DER") : "PINZA";
        if (teclaCambiar == KeyCode.None) teclaCambiar = izquierda ? KeyCode.V : KeyCode.M;   // V (no C: la C es para centrar la pinza física)
    }

    // Dirección hacia donde apunta la pinza (del mango a la punta)
    public Vector3 Direccion()
    {
        Vector3 d = punta.position - transform.position;
        if (d.sqrMagnitude < 1e-8f) d = transform.right;
        return d.normalized;
    }

    // Punto que toca: la punta de las mandíbulas o del gancho
    public Vector3 Punta()
    {
        if (tipo == Tipo.Cauterizador) return punta.position + Direccion() * largoPunta * 0.82f;
        return punta.position;
    }

    public float LargoPunta { get { return largoPunta; } }

    void CrearPuntas()
    {
        Vector3 dir = Direccion();
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir);

        // ----- Gancho del cauterizador (tubito + gancho en L) -----
        gancho = new GameObject("PuntaCauterizador");
        gancho.transform.SetParent(transform, false);
        gancho.transform.SetPositionAndRotation(punta.position, rot);
        // Vaina aislante (negra) + varilla de metal delgada + gancho en "L" (como el de electrocauterio laparoscópico)
        GameObject vaina = Primitiva(PrimitiveType.Cylinder, gancho.transform, new Color(0.08f, 0.08f, 0.09f));
        // la vaina empieza DETRÁS de la punta (donde estaban las mandíbulas) para que no quede hueco con el tubo
        vaina.transform.localScale = new Vector3(largoPunta * 0.3f, largoPunta * 0.7f, largoPunta * 0.3f);
        vaina.transform.localPosition = new Vector3(0, -largoPunta * 0.3f, 0);
        GameObject varilla = Primitiva(PrimitiveType.Cylinder, gancho.transform, new Color(0.78f, 0.78f, 0.8f));
        varilla.transform.localScale = new Vector3(largoPunta * 0.06f, largoPunta * 0.21f, largoPunta * 0.06f);
        varilla.transform.localPosition = new Vector3(0, largoPunta * 0.6f, 0);
        GameObject l = Primitiva(PrimitiveType.Cylinder, gancho.transform, new Color(0.78f, 0.78f, 0.8f));
        l.transform.localScale = new Vector3(largoPunta * 0.05f, largoPunta * 0.09f, largoPunta * 0.05f);
        l.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        l.transform.localPosition = new Vector3(largoPunta * 0.08f, largoPunta * 0.82f, 0);
        puntaGancho = l.GetComponent<Renderer>();

    }

    static GameObject Primitiva(PrimitiveType t, Transform padre, Color c)
    {
        GameObject g = GameObject.CreatePrimitive(t);
        Collider col = g.GetComponent<Collider>();
        if (col != null) Destroy(col);          // sin collider: no estorba a la física de la pinza
        g.transform.SetParent(padre, false);
        MaterialesSim.Pintar(g.GetComponent<Renderer>(), c, 0.5f, Color.black);
        return g;
    }

    // Instrumentos disponibles: agarre, tijera y cauterizador
    public const int Disponibles = 3;
    public void Cambiar(Tipo t) { tipo = t; Aplicar(); }
    public void Siguiente() { Cambiar((Tipo)(((int)tipo + 1) % Disponibles)); }

    void Aplicar()
    {
        tipoAplicado = tipo;
        bool mandibulasVisibles = tipo == Tipo.Agarre || tipo == Tipo.Tijera;
        for (int i = 0; i < mandibulas.Count; i++)
        {
            if (mandibulas[i] == null) continue;
            mandibulas[i].enabled = mandibulasVisibles;
            Color c = tipo == Tipo.Tijera ? new Color(0.82f, 0.84f, 0.88f) : coloresMandibula[i];
            MaterialesSim.Pintar(mandibulas[i], c, tipo == Tipo.Tijera ? 0.9f : -1f);
        }
        if (gancho != null) gancho.SetActive(tipo == Tipo.Cauterizador);

        if (pz != null) pz.puedeAgarrar = tipo == Tipo.Agarre;
        if (tipo == Tipo.Tijera && tijera == null) tijera = gameObject.AddComponent<TijeraCorte>();
        if (tijera != null) tijera.activa = tipo == Tipo.Tijera || tipo == Tipo.Agarre;   // la pinza de agarre también corta el tejido de la Tarea 4 (como antes)
    }

    void Update()
    {
        CorteTijeraEsteFrame = false;
        if (pz == null) return;
        if (tipo != tipoAplicado) Aplicar();       // por si lo cambian en el Inspector

        bool menu = PanelTareas.EscribiendoNombre;
        if (!menu && teclaCambiar != KeyCode.None && Input.GetKeyDown(teclaCambiar)) Siguiente();
        if (menu || PanelTareas.Pausado) { Energizado = false; Brillo(false); return; }

        float a = pz.apertura;

        // Tijera: un corte cada vez que se abre y se vuelve a cerrar
        if (a >= 0.5f) listaTijera = true;
        if (tipo == Tipo.Tijera && listaTijera && a <= 0.15f) { listaTijera = false; CorteTijeraEsteFrame = true; }

        // Cauterizador: encendido mientras la pinza está cerrada
        Energizado = tipo == Tipo.Cauterizador && a <= umbralEnergia;
        Brillo(Energizado);

        // En el tejido de la Tarea de corte también funciona el cauterizador
        Vector3 p = Punta();
        if (Energizado)
        {
            tQuema -= Time.deltaTime;
            if (tQuema <= 0f)
                foreach (TejidoCortable t in TejidoCortable.Todos)
                    if (t != null && t.Contiene(p)) { t.CortarEn(p); tQuema = cadaCuantoQuemaTejido; break; }
        }
    }

    void Brillo(bool on)
    {
        if (puntaGancho == null) return;
        // encendido: la puntita se pone naranja (brillo suave, sin deslumbrar)
        Color c = on ? new Color(1f, 0.5f, 0.15f) : new Color(0.78f, 0.78f, 0.8f);
        MaterialesSim.Pintar(puntaGancho, c, 0.8f, on ? new Color(1f, 0.4f, 0.08f) * 0.8f : Color.black);
    }

    void OnGUI()
    {
        if (PanelTareas.EscribiendoNombre) return;
        string txt = "<b>" + Lado + ":</b> " + Nombres[(int)tipo] + (Energizado ? "  <color=#ffaa33>(ENCENDIDO)</color>" : "") +
                     "   <color=#bbbbbb>(" + teclaCambiar + " = cambiar)</color>";
        GUIStyle s = new GUIStyle(GUI.skin.box) { fontSize = 14, richText = true, alignment = TextAnchor.MiddleCenter };
        s.normal.textColor = Color.white;
        s.padding = new RectOffset(10, 10, 5, 5);
        GUIContent c = new GUIContent(txt);
        Vector2 tam = s.CalcSize(c);
        bool der = Lado == "DER";
        float x = der ? Screen.width - tam.x - 12f : 12f;
        GUI.Box(new Rect(x, Screen.height - tam.y - 52f, tam.x, tam.y), c, s);
    }
}

// Ayuda para colores de materiales (funciona con URP y con el render normal)
public static class MaterialesSim
{
    // suavidad < 0 = no la cambia
    public static void Pintar(Renderer r, Color c, float suavidad = -1f, Color? emision = null)
    {
        if (r == null) return;
        Material m = r.material;
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (suavidad >= 0f)
        {
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", suavidad);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", suavidad);
        }
        if (emision.HasValue)
        {
            Color e = emision.Value;
            if (e.maxColorComponent > 0.001f) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", e);
        }
    }

    // Relieve (normal map)
    public static void Relieve(Renderer r, Texture2D t, float fuerza)
    {
        if (r == null || t == null) return;
        Material m = r.material;
        if (m.HasProperty("_BumpMap"))
        {
            m.SetTexture("_BumpMap", t);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", fuerza);
            m.EnableKeyword("_NORMALMAP");
        }
    }

    // Acero inoxidable (charola)
    public static void Metal(Renderer r, Color c)
    {
        Pintar(r, c, 0.58f);   // acero cepillado: brillo suave, sin reflejos azules de espejo
        Material m = r.material;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.75f);
    }

    // Pone una textura (los órganos)
    public static void Textura(Renderer r, Texture2D t)
    {
        if (r == null || t == null) return;
        Material m = r.material;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t);
    }

    // Material transparente (humo). Si el render no lo permite, queda opaco y no pasa nada.
    public static void Transparente(Renderer r, Color c)
    {
        Material m = r.material;
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
        }
        Pintar(r, c);
    }
}
