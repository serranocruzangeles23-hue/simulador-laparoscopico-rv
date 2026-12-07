using UnityEngine;
using System.Collections.Generic;

// ENTORNO DE CIRUGÍA: colecistectomía simplificada (sacar la vesícula).
public class TareaCirugia : TareaBase
{
    [Header("Tamaño")]
    [Tooltip("Ancho de la caja real en cm (para calcular el tamaño de los órganos). Más grande = órganos más chicos.")]
    public float anchoCajaCm = 36f;

    [Header("Ayudas")]
    public bool sombraDeLaPunta = true;

    [Header("Feedback")]
    public bool sonidos = true;
    [Range(0f, 1f)] public float volumen = 0.6f;


    protected override string NombrePorDefecto { get { return "Cirugía de vesícula"; } }

    // ---------- Las 4 tareas ----------
    PasoCirugia pSellar, pCortar, pSangrado, pExtraer;
    int frameReinicio = -1;

    // ---------- Piezas ----------
    class Estructura
    {
        public string nombre;
        public Vector3 a, b;
        public float radio;
        public readonly List<GameObject> segmentos = new List<GameObject>();
        public Color color;
        public float tSello;
        public bool sellada, cortada, sangrando;
        public Vector3 puntoSello;
        public Fuente fuente;

        public Vector3 medio;            // punto medio de la curva

        // Distancia a la línea a -> medio -> b
        public float Distancia(Vector3 p, out Vector3 q)
        {
            Vector3 q1, q2;
            float d1 = Seg(p, a, medio, out q1), d2 = Seg(p, medio, b, out q2);
            if (d1 < d2) { q = q1; return d1; }
            q = q2; return d2;
        }

        static float Seg(Vector3 p, Vector3 x, Vector3 y, out Vector3 q)
        {
            Vector3 ab = y - x;
            float t = Mathf.Clamp01(Vector3.Dot(p - x, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            q = x + ab * t;
            return Vector3.Distance(p, q);
        }
    }

    class Sangrado { public GameObject esfera; public Vector3 pos; public float radio, t; public bool sellado; public Fuente fuente; }
    class Fuente { public Vector3 pos; public float hasta, cadaCuanto, tGota; public bool activa = true; }
    class Gota { public GameObject g; public Vector3 v; }
    class Charco { public GameObject g; public float tam, max; }
    class Humo { public GameObject g; public float t; public Renderer r; }
    class EstadoHerr { public float tDano, tMarca, tError = -10f, tErrorCorte = -10f; public Vector3 ultimaMarca; public GameObject sombra; public Renderer rSombra; public bool tocando; public int contacto; }

    GameObject raiz;
    float u = 0.03f;
    float yPiso;
    Vector2 tamPiso = new Vector2(30f, 25f);   // cm
    readonly List<Estructura> estructuras = new List<Estructura>();
    readonly List<Sangrado> sangrados = new List<Sangrado>();
    readonly List<Collider> organos = new List<Collider>();
    readonly List<Collider> solidos = new List<Collider>();
    readonly List<Collider> otrosTejidos = new List<Collider>();   // grasa y cavidad: cortarlos o quemarlos también es error
    readonly Dictionary<Collider, string> nombreOrgano = new Dictionary<Collider, string>();
    readonly List<Fuente> fuentes = new List<Fuente>();
    readonly List<Gota> gotas = new List<Gota>();
    readonly List<Charco> charcos = new List<Charco>();
    readonly List<Humo> humos = new List<Humo>();
    readonly List<GameObject> marcas = new List<GameObject>();
    readonly Dictionary<HerramientaPinza, EstadoHerr> estados = new Dictionary<HerramientaPinza, EstadoHerr>();

    GameObject vesicula;
    Vector3 posIniVesicula;
    Quaternion rotIniVesicula;
    bool vesiculaLibre, vesiculaExtraida;
    Bounds zonaBolsa;
    // Interior real de la charola (elipse en el plano de la charola), para saber si la vesícula quedó ADENTRO
    Vector3 charolaCentro; Quaternion charolaRot = Quaternion.identity;
    float charolaMedioLargo, charolaMedioAncho, charolaAlto;
    float tQuieta;   // cuánto tiempo lleva quieta dentro de la charola
    float tFuera; bool avisoFuera;

    string mensaje = "";
    float tMensaje = -10f;
    Color colorMensaje = Color.white;

    static readonly Color cArteria = new Color(0.72f, 0.07f, 0.09f);
    static readonly Color cConducto = new Color(0.52f, 0.6f, 0.26f);
    static readonly Color cSellado = new Color(0.82f, 0.76f, 0.62f);
    static readonly Color cQuemado = new Color(0.12f, 0.07f, 0.05f);
    static readonly Color cSangre = new Color(0.42f, 0.0f, 0.02f);

    // ======================================================================
    protected override void Awake()
    {
        base.Awake();
        mostrarEnPanel = false;   // en el panel salen las 4 tareas, no esta
        pSellar = CrearPaso("Cirugia1_Sellar", "Cirugía 1: Sellar vasos",
            "Con el CAUTERIZADOR, cierra la pinza sobre la arteria (roja) y el conducto (verde) hasta que se pongan blancos.");
        pCortar = CrearPaso("Cirugia2_Cortar", "Cirugía 2: Cortar vasos",
            "Con la TIJERA, córtalos en la parte sellada. Cortar sin sellar hace que sangre (error).");
        pSangrado = CrearPaso("Cirugia3_Sangrado", "Cirugía 3: Controlar sangrados",
            "Con el CAUTERIZADOR, sella los 3 puntos que laten en rojo en el hígado.");
        pExtraer = CrearPaso("Cirugia4_Extraer", "Cirugía 4: Extraer vesícula",
            "Con la PINZA DE AGARRE, toma la vesícula ya libre y métela en la charola de riñón (la de acero).");
    }

    PasoCirugia CrearPaso(string objeto, string nombre, string ayuda)
    {
        GameObject g = new GameObject(objeto);
        g.transform.SetParent(transform, false);
        PasoCirugia p = g.AddComponent<PasoCirugia>();
        p.nombreTarea = nombre;
        p.coordinador = this;
        p.ayuda = ayuda;
        return p;
    }

    void Start()
    {
        if (raiz == null) Construir();
    }

    void OnEnable() { RegistrarSolidos(true); PintarParedes(true); }
    void OnDisable() { RegistrarSolidos(false); SonidosSim.Zumbido(false); PintarParedes(false); }

    // ---------- Paredes de la caja con aspecto de cavidad abdominal (solo en este entorno) ----------
    [Header("Paredes")]
    public bool paredesComoCavidad = true;
    Texture2D texPared, nPared;
    Material matPared;
    readonly Dictionary<Renderer, Material[]> materialesOriginales = new Dictionary<Renderer, Material[]>();

    void PintarParedes(bool cirugia)
    {
        if (cirugia && (!paredesComoCavidad || texPared == null)) return;
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r == null || r.transform.IsChildOf(transform)) continue;
            string n = r.name.ToLower();
            if (!(n.Contains("pared") || n.Contains("techo") || n.Contains("wall"))) continue;
            if (cirugia)
            {
                if (!materialesOriginales.ContainsKey(r)) materialesOriginales[r] = r.sharedMaterials;
                Material[] ms = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < ms.Length; i++) ms[i] = MatPared();
                r.sharedMaterials = ms;
            }
            else
            {
                Material[] orig;
                if (materialesOriginales.TryGetValue(r, out orig)) r.sharedMaterials = orig;
            }
        }
        if (!cirugia) materialesOriginales.Clear();
    }

    Material MatPared()
    {
        if (matPared == null)
        {
            matPared = new Material(MaterialBase());
            matPared.name = "ParedCavidad";
            matPared.color = new Color(0.92f, 0.78f, 0.76f);
            if (matPared.HasProperty("_BaseColor")) matPared.SetColor("_BaseColor", new Color(0.92f, 0.78f, 0.76f));
            if (matPared.HasProperty("_Smoothness")) matPared.SetFloat("_Smoothness", 0.55f);
            Vector2 rep = new Vector2(3f, 2f);   // que la textura se repita y no se vea estirada
            if (matPared.HasProperty("_BaseMap")) { matPared.SetTexture("_BaseMap", texPared); matPared.SetTextureScale("_BaseMap", rep); }
            if (matPared.HasProperty("_MainTex")) { matPared.SetTexture("_MainTex", texPared); matPared.SetTextureScale("_MainTex", rep); }
            if (matPared.HasProperty("_BumpMap") && nPared != null)
            {
                matPared.SetTexture("_BumpMap", nPared); matPared.SetTextureScale("_BumpMap", rep);
                if (matPared.HasProperty("_BumpScale")) matPared.SetFloat("_BumpScale", 0.5f);
                matPared.EnableKeyword("_NORMALMAP");
            }
        }
        return matPared;
    }

    void RegistrarSolidos(bool si)
    {
        foreach (Collider c in solidos)
        {
            ControlTrocar.Solidos.Remove(c);
            if (si && c != null) ControlTrocar.Solidos.Add(c);
        }
    }

    // Reinicia todo el entorno (lo llaman esta tarea y cualquiera de las 4)
    public void ReiniciarDesdePaso()
    {
        if (frameReinicio == Time.frameCount) return;
        Reiniciar();
    }

    protected override void ReiniciarTarea()
    {
        if (frameReinicio == Time.frameCount) return;
        frameReinicio = Time.frameCount;
        foreach (PasoCirugia p in new[] { pSellar, pCortar, pSangrado, pExtraer })
            if (p != null) p.Reiniciar();
        Construir();
    }

    // ---------- Dónde va todo ----------
    void CalcularMarco(out Vector3 centro, out Quaternion rot)
    {
        string n;
        yPiso = PisoSimulador.Altura(transform.position, out n);

        PanelTareas panel = FindAnyObjectByType<PanelTareas>();
        float cmPorUnidad = panel != null ? panel.cmPorUnidad : 15f;
        float uPorPanel = 1f / Mathf.Max(cmPorUnidad, 0.01f);

        Collider piso = null; float area = 0f;
        foreach (Collider c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger) continue;
            string nm = c.name.ToLower();
            if (!(nm.Contains("piso") || nm.Contains("suelo") || nm.Contains("floor"))) continue;
            float a = c.bounds.size.x * c.bounds.size.z;
            if (a > area) { area = a; piso = c; }
        }

        Vector3 c0;
        Vector3 f = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
        rot = Quaternion.LookRotation(f.normalized, Vector3.up);   // +Z = lejos de la cámara, +X = derecha

        if (piso != null)
        {
            c0 = piso.bounds.center;
            float w = Mathf.Max(piso.bounds.size.x, piso.bounds.size.z);
            u = w / anchoCajaCm;
            if (u > uPorPanel * 3f || u < uPorPanel / 3f) u = uPorPanel;
            // tamaño del piso visto desde la cámara (para la cavidad)
            Vector3 r = rot * Vector3.right, fw = rot * Vector3.forward;
            Vector3 e = piso.bounds.extents;
            float ancho = 2f * (Mathf.Abs(r.x) * e.x + Mathf.Abs(r.z) * e.z);
            float fondo = 2f * (Mathf.Abs(fw.x) * e.x + Mathf.Abs(fw.z) * e.z);
            tamPiso = new Vector2(ancho / u, fondo / u);
        }
        else
        {
            c0 = Vector3.zero; int k = 0;
            foreach (ControlTrocar t in FindObjectsByType<ControlTrocar>(FindObjectsSortMode.None)) { c0 += t.transform.position; k++; }
            if (k > 0) c0 /= k;
            u = uPorPanel;
        }
        centro = new Vector3(c0.x, yPiso, c0.z);
    }

    Vector3 W(float x, float y, float z) { return raiz.transform.TransformPoint(new Vector3(x, y, z) * u); }

    // ======================================================================
    //  ARMAR LOS ÓRGANOS
    // ======================================================================
    const float FONDO = 2.5f;   // cm que se recorre todo hacia el fondo

    void Construir()
    {
        RegistrarSolidos(false);
        if (raiz != null) Destroy(raiz);
        estructuras.Clear(); sangrados.Clear(); organos.Clear(); solidos.Clear(); nombreOrgano.Clear(); otrosTejidos.Clear();
        fuentes.Clear(); gotas.Clear(); charcos.Clear(); humos.Clear(); marcas.Clear(); estados.Clear();
        vesiculaLibre = false; vesiculaExtraida = false; vesiculaEnPinza = false; tQuieta = 0f;

        Vector3 centro; Quaternion rot;
        CalcularMarco(out centro, out rot);
        raiz = new GameObject("Organos");
        raiz.transform.SetParent(transform, false);
        raiz.transform.SetPositionAndRotation(centro, rot);

        // ----- Texturas (color) y relieve (normal map) -----
        Texture2D tHigado = TexturaOrganica(new Color(0.55f, 0.20f, 0.18f), new Color(0.42f, 0.13f, 0.12f), new Color(0.64f, 0.32f, 0.29f), 5f, 0.04f, 1);
        Texture2D tVesicula = TexturaOrganica(new Color(0.68f, 0.68f, 0.40f), new Color(0.52f, 0.54f, 0.30f), new Color(0.78f, 0.56f, 0.40f), 3f, 0.3f, 2);
        Texture2D tGrasa = TexturaOrganica(new Color(0.93f, 0.80f, 0.46f), new Color(0.82f, 0.64f, 0.32f), new Color(0.85f, 0.45f, 0.35f), 10f, 0.25f, 5);
        Texture2D tCavidad = TexturaOrganica(new Color(0.78f, 0.55f, 0.50f), new Color(0.66f, 0.43f, 0.40f), new Color(0.72f, 0.40f, 0.38f), 4f, 0.25f, 6);
        Texture2D nFino = MapaNormal(8f, 0.6f, 11);    // poros finos (hígado)
        Texture2D nSuave = MapaNormal(5f, 0.8f, 12);    // ondulado suave (vesícula, cavidad)
        Texture2D nGrumo = MapaNormal(9f, 2.0f, 13);    // grasa

        texPared = tCavidad; nPared = nSuave; matPared = null;
        if (isActiveAndEnabled) PintarParedes(true);

        // ----- Cavidad: cubre TODO el piso de la caja y sube un poco en las orillas -----
        float y0 = 0.35f;
        Cavidad(tCavidad, nSuave);

        float dz = FONDO;
        float dx = -3f;   // todo un poco a la izquierda (más centrado; la charola queda a la derecha)

        // ----- Hígado: una sola pieza en forma de cuña, más grueso atrás y a la derecha -----
        Collider h1 = OrganoMalla("Higado", new Vector3(0.5f + dx, y0 + 0.55f, 6.8f + dz), new Vector3(17f, 3.4f, 7.5f), new Vector3(-2, 4, 0),
                                  FormaHigado, tHigado, nFino, 0.94f, "hígado", 0.01f, 1, 0.2f);

        // ----- Vesícula: pera, debajo del borde del hígado, cuello hacia la cámara -----
        vesicula = OrganoMalla("Vesicula", new Vector3(1.6f + dx, y0 + 1.0f, -0.9f + dz), new Vector3(2.5f, 2.2f, 5.8f), new Vector3(-6, 8, 0),
                               FormaVesicula, tVesicula, nSuave, 0.97f, "vesícula", 0.006f, 2, 0.25f).gameObject;
        if (vesicula != null)
        {
            posIniVesicula = vesicula.transform.position;
            rotIniVesicula = vesicula.transform.rotation;
        }

        // ----- Grasa en grumos alrededor -----
        Vector3[] grasa = { new Vector3(3.8f, 0.2f, -3.9f), new Vector3(4.8f, 0.15f, -2.8f), new Vector3(-1.7f, 0.15f, -4.6f),
                            new Vector3(-2.6f, 0.12f, -3.6f), new Vector3(5.8f, 0.2f, 1.6f), new Vector3(-4.5f, 0.15f, 0.8f) };
        for (int i = 0; i < grasa.Length; i++)
            OrganoMalla("Grasa" + i, new Vector3(grasa[i].x + dx, y0 + grasa[i].y, grasa[i].z + dz), new Vector3(2.2f, 0.85f, 1.9f) * Random.Range(0.8f, 1.15f),
                        new Vector3(0, Random.Range(0f, 360f), 0), FormaGrasa, tGrasa, nGrumo, 0.7f, null, 0.09f);

        // ----- Vía biliar y vasos -----
        Tubo("Coledoco", new Vector3(5.4f + dx, y0 + 0.3f, -1.4f + dz), new Vector3(4.0f + dx, y0 + 0.3f, -6.4f + dz), 0.55f, new Color(0.6f, 0.64f, 0.32f), 0.6f);
        Tubo("ArteriaHepatica", new Vector3(-1.2f + dx, y0 + 0.25f, 0.8f + dz), new Vector3(-3.4f + dx, y0 + 0.25f, -6.2f + dz), 0.4f, new Color(0.62f, 0.07f, 0.09f), -0.5f);
        estructuras.Add(Tubo("conducto cístico", new Vector3(1.8f + dx, y0 + 0.75f, -3.6f + dz), new Vector3(4.4f + dx, y0 + 0.35f, -5.9f + dz), 0.45f, cConducto, 0.4f));
        estructuras.Add(Tubo("arteria cística", new Vector3(1.0f + dx, y0 + 0.95f, -3.3f + dz), new Vector3(-2.7f + dx, y0 + 0.3f, -5.6f + dz), 0.35f, cArteria, -0.4f));

        // ----- Puntos de sangrado en el borde del hígado -----
        Physics.SyncTransforms();
        Vector3[] desde = { new Vector3(-2.4f + dx, 3f, -1.6f + dz), new Vector3(5.8f + dx, 3f, -1.2f + dz), new Vector3(-6.5f + dx, 3f, 1.0f + dz) };
        foreach (Vector3 d in desde)
        {
            if (h1 == null) break;
            Vector3 p = h1.ClosestPoint(W(d.x, d.y, d.z));
            GameObject s = Esfera(p, 0.6f * u, new Color(0.8f, 0.02f, 0.05f), null);
            Sangrado sg = new Sangrado { esfera = s, pos = p, radio = 0.35f * u };
            sg.fuente = new Fuente { pos = p, hasta = float.MaxValue, cadaCuanto = 0.8f };
            fuentes.Add(sg.fuente);
            sangrados.Add(sg);
        }

        // ----- Charola de riñón de acero (para la vesícula), adelante a la derecha -----
        CharolaRinon(new Vector3(Mathf.Min(9.5f, tamPiso.x * 0.5f - 6.5f), y0, 0.5f + dz));

        foreach (Collider c in organos) solidos.Add(c);
        if (isActiveAndEnabled) RegistrarSolidos(true);
        ActualizarTextos();
    }

    // ---------- Formas (sobre una esfera de radio 0.5) ----------
    static Vector3 FormaHigado(Vector3 p)
    {
        // Lóbulo derecho grande y abombado (a la izquierda de la cámara, como se ve en laparoscopía)
        // y lóbulo izquierdo delgado que se afila hacia la derecha.
        float tx = Mathf.Clamp01(p.x + 0.5f);                                   // 0 = izquierda, 1 = derecha
        float tz = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p.z + 0.5f));         // 0 = borde de adelante, 1 = atrás
        float domo = Mathf.Lerp(1.3f, 0.28f, Mathf.SmoothStep(0f, 1f, tx));
        float grosor = domo * Mathf.Lerp(0.32f, 1f, tz);
        float y = p.y * grosor;
        if (y < 0f) y *= 0.35f;                                                 // base plana (se apoya)
        float z = p.z * Mathf.Lerp(1f, 0.55f, Mathf.Pow(tx, 1.6f));            // se afila a la derecha
        // hendidura entre lóbulos (ligamento falciforme)
        float hend = Mathf.Exp(-Mathf.Pow((p.x - 0.05f) / 0.04f, 2f));
        if (y > 0f) y -= hend * 0.05f;
        z += hend * Mathf.Clamp01(-p.z * 2f + 0.3f) * 0.1f;
        z += Mathf.Sin(p.x * 8f) * 0.01f * Mathf.Clamp01(-p.z * 2f);            // borde de adelante ondulado
        return new Vector3(p.x, y, z);
    }

    static Vector3 FormaVesicula(Vector3 p)
    {
        float t = p.z + 0.5f;                                                 // 0 = cuello, 1 = fondo
        float f = Mathf.Lerp(0.32f, 1.05f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f)));
        float x = p.x * f + Mathf.Sin(t * Mathf.PI) * 0.05f;                  // un poquito curva
        return new Vector3(x, p.y * f, p.z);
    }

    static Vector3 FormaGrasa(Vector3 p)
    {
        Vector3 q = p;
        if (q.y < 0f) q.y *= 0.4f;
        return q;
    }

    // Órgano hecho con una esfera de alta resolución deformada, con textura y relieve
    Collider OrganoMalla(string nombre, Vector3 pos, Vector3 escala, Vector3 rotEuler, System.Func<Vector3, Vector3> forma,
                         Texture2D tex, Texture2D normal, float brillo, string nombreBonito, float ruido, int eje = 0, float relieve = 0.4f)
    {
        GameObject g = new GameObject(nombre);
        g.transform.SetParent(raiz.transform, false);
        g.transform.localPosition = pos * u;
        g.transform.localRotation = Quaternion.Euler(rotEuler);
        g.transform.localScale = escala * u;

        Mesh m = EsferaUV(36, 56);
        Vector3[] v = m.vertices;
        float semilla = Random.Range(0f, 100f);
        for (int i = 0; i < v.Length; i++)
        {
            // Los "polos" de la esfera van en las puntas (no arriba), así no se ve el remolino
            if (eje == 1) v[i] = new Vector3(v[i].y, -v[i].x, v[i].z);
            else if (eje == 2) v[i] = new Vector3(v[i].x, -v[i].z, v[i].y);
            Vector3 p = forma(v[i]);
            float n = Mathf.PerlinNoise(v[i].x * 5f + semilla, v[i].z * 5f + v[i].y * 4f + semilla) - 0.5f;
            v[i] = p + v[i].normalized * n * ruido * 2f;
        }
        m.vertices = v;
        CerrarCostura(m, 36, 56);

        g.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = MaterialBase();
        MeshCollider mc = g.AddComponent<MeshCollider>();
        mc.sharedMesh = m;
        mc.convex = true;

        MaterialesSim.Pintar(r, Color.white, brillo);
        MaterialesSim.Textura(r, tex);
        MaterialesSim.Relieve(r, normal, relieve);
        if (nombreBonito != null)
        {
            organos.Add(mc);
            nombreOrgano[mc] = nombreBonito;
        }
        else { otrosTejidos.Add(mc); nombreOrgano[mc] = "tejido graso"; }
        return mc;
    }

    static Bounds Limites(Renderer[] rs)
    {
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Material de base (el mismo shader que usan los objetos de Unity en este proyecto)
    Material matBase;
    Material MaterialBase()
    {
        if (matBase == null)
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            matBase = new Material(tmp.GetComponent<Renderer>().sharedMaterial);
            Destroy(tmp);
        }
        return matBase;
    }

    static Mesh EsferaUV(int lat, int lon)
    {
        Vector3[] v = new Vector3[(lat + 1) * (lon + 1)];
        Vector2[] uv = new Vector2[v.Length];
        for (int i = 0; i <= lat; i++)
        {
            float fi = Mathf.PI * i / lat;
            for (int j = 0; j <= lon; j++)
            {
                float th = 2f * Mathf.PI * j / lon;
                v[i * (lon + 1) + j] = 0.5f * new Vector3(Mathf.Sin(fi) * Mathf.Cos(th), Mathf.Cos(fi), Mathf.Sin(fi) * Mathf.Sin(th));
                uv[i * (lon + 1) + j] = new Vector2(j / (float)lon * 2f, i / (float)lat);
            }
        }
        int[] tr = new int[lat * lon * 6];
        int k = 0;
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int a = i * (lon + 1) + j, b = a + lon + 1;
                tr[k++] = a; tr[k++] = a + 1; tr[k++] = b;
                tr[k++] = a + 1; tr[k++] = b + 1; tr[k++] = b;
            }
        Mesh m = new Mesh();
        m.vertices = v; m.uv = uv; m.triangles = tr;
        return m;
    }

    // Recalcula normales y empareja las de la costura y los polos (para que no se vea la "línea")
    static void CerrarCostura(Mesh m, int lat, int lon)
    {
        m.RecalculateNormals();
        Vector3[] n = m.normals;
        for (int i = 0; i <= lat; i++)
        {
            int a = i * (lon + 1), b = a + lon;
            Vector3 s = (n[a] + n[b]).normalized;
            n[a] = s; n[b] = s;
        }
        for (int fila = 0; fila <= lat; fila += lat)
        {
            Vector3 s = Vector3.zero;
            for (int j = 0; j <= lon; j++) s += n[fila * (lon + 1) + j];
            s.Normalize();
            for (int j = 0; j <= lon; j++) n[fila * (lon + 1) + j] = s;
        }
        m.normals = n;
        m.RecalculateTangents();
        m.RecalculateBounds();
    }

    MeshCollider cavidadMalla;

    // Altura (mundo) de la superficie de la carne en un punto; la más alta bajo la huella
    float AlturaCarne(Bounds b)
    {
        // revisa una rejilla de 7x7 puntos bajo toda la huella y toma el más alto
        float y = float.MinValue;
        for (int i = 0; i < 7; i++)
            for (int j = 0; j < 7; j++)
            {
                Vector3 p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, i / 6f), b.max.y + 10f * u, Mathf.Lerp(b.min.z, b.max.z, j / 6f));
                RaycastHit h;
                if (cavidadMalla != null && cavidadMalla.Raycast(new Ray(p, Vector3.down), out h, 40f * u)) y = Mathf.Max(y, h.point.y);
            }
        return y == float.MinValue ? raiz.transform.position.y : y;
    }

    // Baja (o sube) un objeto para que su parte de abajo toque la carne
    void Apoyar(GameObject g, Renderer[] rs, float hundir)
    {
        Physics.SyncTransforms();
        Bounds b = Limites(rs);
        float suelo = AlturaCarne(b);
        g.transform.position += Vector3.up * (suelo - b.min.y - hundir);
    }

    // ---------- Cavidad que cubre todo el piso ----------
    void Cavidad(Texture2D tex, Texture2D normal)
    {
        float ancho = tamPiso.x * 1.04f, fondo = tamPiso.y * 1.04f;
        int nx = 64, nz = 54;
        Vector3[] v = new Vector3[(nx + 1) * (nz + 1)];
        Vector2[] uv = new Vector2[v.Length];
        float s = Random.Range(0f, 50f);
        for (int iz = 0; iz <= nz; iz++)
            for (int ix = 0; ix <= nx; ix++)
            {
                float x = (ix / (float)nx - 0.5f) * ancho, z = (iz / (float)nz - 0.5f) * fondo;
                float borde = Mathf.Min(ancho * 0.5f - Mathf.Abs(x), fondo * 0.5f - Mathf.Abs(z));
                float y = Mathf.PerlinNoise(x * 0.25f + s, z * 0.25f + s) * 0.3f + 0.15f;   // siempre arriba del piso
                y += 2.2f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(borde / 3.5f)));        // sube en las orillas (pared del abdomen)
                v[iz * (nx + 1) + ix] = new Vector3(x, y, z) * u;
                uv[iz * (nx + 1) + ix] = new Vector2(x / 14f, z / 14f);
            }
        int[] tr = new int[nx * nz * 6];
        int k = 0;
        for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                int a = iz * (nx + 1) + ix, b = a + nx + 1;
                tr[k++] = a; tr[k++] = b; tr[k++] = a + 1;
                tr[k++] = a + 1; tr[k++] = b; tr[k++] = b + 1;
            }
        Mesh m = new Mesh();
        m.vertices = v; m.uv = uv; m.triangles = tr;
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();

        GameObject g = new GameObject("Cavidad");
        g.transform.SetParent(raiz.transform, false);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = MaterialBase();
        MaterialesSim.Pintar(r, Color.white, 0.6f);
        MaterialesSim.Textura(r, tex);
        MaterialesSim.Relieve(r, normal, 0.6f);

        // Para saber la altura exacta de la carne (apoyar la charola)
        cavidadMalla = g.AddComponent<MeshCollider>();
        cavidadMalla.sharedMesh = m;

        // Lo que se toca: una losa delgada (la punta y las gotas se detienen ahí)
        BoxCollider bc = g.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 0.15f * u, 0f);
        bc.size = new Vector3(ancho * u, 0.3f * u, fondo * u);
        solidos.Add(bc);
        otrosTejidos.Add(bc); nombreOrgano[bc] = "tejido de la cavidad";
    }

    // ---------- Vasos y conductos (curvitos) ----------
    Estructura Tubo(string nombre, Vector3 a, Vector3 b, float diamCm, Color c, float curva)
    {
        Estructura e = new Estructura { nombre = nombre, color = c };
        Vector3 medio = (a + b) * 0.5f + Vector3.Cross(Vector3.up, (b - a).normalized) * curva;
        int n = 18;
        Vector3 Bez(float t) { return (1 - t) * (1 - t) * a + 2 * (1 - t) * t * medio + t * t * b; }
        for (int i = 0; i < n; i++)
        {
            Vector3 p0 = Bez(i / (float)n) * u, p1 = Bez((i + 1) / (float)n) * u;
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            g.name = nombre + "_" + i;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(raiz.transform, false);
            g.transform.localPosition = (p0 + p1) * 0.5f;
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, p1 - p0);
            float d = diamCm * u;
            g.transform.localScale = new Vector3(d, (p1 - p0).magnitude * 0.5f + d * 0.5f, d);
            MaterialesSim.Pintar(g.GetComponent<Renderer>(), c, 0.88f);
            e.segmentos.Add(g);
        }
        // Para medir distancias se usa la recta entre los extremos y el punto medio de la curva
        e.a = W(a.x, a.y, a.z); e.b = W(b.x, b.y, b.z);
        e.medio = raiz.transform.TransformPoint(Bez(0.5f) * u);
        e.radio = diamCm * 0.5f * u;
        return e;
    }

    // ---------- Charola de riñón de acero inoxidable ----------
    void CharolaRinon(Vector3 pos)
    {
        int n = 120;
        float largo = 9.5f, ancho = 5.2f, alto = 1.9f;
        // Contorno de frijol (cm, centrado)
        Vector3[] borde = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = 2f * Mathf.PI * i / n;
            float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            // puntas redondas y anchas (superelipse)
            float x = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.8f) * largo * 0.5f;
            float z = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 0.8f) * ancho * 0.5f;
            if (z > 0f) z -= ancho * 0.38f * Mathf.Exp(-Mathf.Pow(ca / 0.5f, 2f)) * sa;   // lado cóncavo (la forma de riñón)
            borde[i] = new Vector3(x, 0f, z);
        }
        // Perfil: fondo -> pared -> borde enrollado
        // fondo plano, curva suave hacia arriba, pared y borde enrollado (como las de acero de quirófano)
        float[] esc = { 0f, 0.55f, 0.72f, 0.8f, 0.86f, 0.91f, 0.95f, 0.98f, 1.0f, 1.025f, 1.045f, 1.055f, 1.05f, 1.035f };
        float[] alt = { 0f, 0f, 0.02f, 0.08f, 0.2f, 0.38f, 0.58f, 0.78f, 0.93f, 1.0f, 1.02f, 0.97f, 0.91f, 0.89f };
        int capas = esc.Length;
        List<Vector3> v = new List<Vector3>(); List<Vector2> uv = new List<Vector2>(); List<int> tr = new List<int>();
        for (int c = 0; c < capas; c++)
            for (int i = 0; i <= n; i++)
            {
                Vector3 b = borde[i % n];
                v.Add(new Vector3(b.x * esc[c], alt[c] * alto, b.z * esc[c]) * u);
                uv.Add(new Vector2(i / (float)n * 6f, c / (float)(capas - 1)));
            }
        for (int c = 0; c < capas - 1; c++)
            for (int i = 0; i < n; i++)
            {
                int a = c * (n + 1) + i, b = a + n + 1;
                tr.Add(a); tr.Add(b); tr.Add(a + 1);
                tr.Add(a + 1); tr.Add(b); tr.Add(b + 1);
            }
        // Dos caras (por dentro y por fuera), cada una con su normal
        Mesh una = new Mesh();
        una.SetVertices(v); una.SetUVs(0, uv); una.SetTriangles(tr, 0);
        una.RecalculateNormals();
        List<Vector3> nor = new List<Vector3>(una.normals);
        int nv = v.Count;
        List<Vector3> v2 = new List<Vector3>(v); v2.AddRange(v);
        List<Vector2> uv2 = new List<Vector2>(uv); uv2.AddRange(uv);
        List<Vector3> n2 = new List<Vector3>(nor); foreach (Vector3 q in nor) n2.Add(-q);
        List<int> tr2 = new List<int>(tr);
        for (int i = 0; i < tr.Count; i += 3) { tr2.Add(tr[i] + nv); tr2.Add(tr[i + 2] + nv); tr2.Add(tr[i + 1] + nv); }
        Mesh m = new Mesh();
        m.SetVertices(v2); m.SetUVs(0, uv2); m.SetNormals(n2); m.SetTriangles(tr2, 0);
        m.RecalculateBounds();

        GameObject g = new GameObject("CharolaRinon");
        g.transform.SetParent(raiz.transform, false);
        g.transform.localPosition = pos * u;
        g.transform.localRotation = Quaternion.Euler(0f, -60f, 0f);   // el lado cóncavo mira hacia la vesícula
        g.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = MaterialBase();
        MaterialesSim.Metal(r, new Color(0.8f, 0.82f, 0.85f));
        MaterialesSim.Textura(r, AceroCepillado());
        MeshCollider mc = g.AddComponent<MeshCollider>();   // cóncavo: la vesícula se queda adentro
        mc.sharedMesh = m;
        Apoyar(g, new Renderer[] { r }, -0.2f * u);         // apoyada en la carne, sin flotar ni que la carne atraviese el fondo

        Physics.SyncTransforms();
        zonaBolsa = r.bounds;
        zonaBolsa.Expand(new Vector3(0f, 2f * u, 0f));
        charolaCentro = new Vector3(g.transform.position.x, r.bounds.min.y, g.transform.position.z);
        charolaRot = g.transform.rotation;
        charolaMedioLargo = largo * 0.5f * u; charolaMedioAncho = ancho * 0.5f * u; charolaAlto = alto * u;
    }

    // Textura de acero cepillado (rayitas finas)
    static Texture2D AceroCepillado()
    {
        int n = 256;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.wrapMode = TextureWrapMode.Repeat;
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x / (float)n, fy = y / (float)n;
                float r = Sin(fx, fy, 80f, 3f) * 0.6f + Sin(fx, fy, 200f, 9f) * 0.4f;   // rayitas a lo largo
                float g = 0.86f + (r - 0.5f) * 0.12f;
                px[y * n + x] = new Color(g, g, g * 1.01f, 1f);
            }
        t.SetPixels(px);
        t.Apply(true);
        return t;
    }

    // ¿El punto está DENTRO de la charola? (no solo cerca de ella)
    bool DentroCharola(Vector3 p)
    {
        Vector3 l = Quaternion.Inverse(charolaRot) * (p - charolaCentro);
        float ex = l.x / Mathf.Max(charolaMedioLargo * 0.92f, 1e-6f), ez = l.z / Mathf.Max(charolaMedioAncho * 0.85f, 1e-6f);
        return ex * ex + ez * ez <= 1f && l.y > -0.3f * u && l.y < charolaAlto + 1.5f * u;
    }

    GameObject Esfera(Vector3 pos, float diam, Color c, Transform padre)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(padre != null ? padre : raiz.transform, true);
        g.transform.position = pos;
        g.transform.localScale = Vector3.one;
        g.transform.localScale = Vector3.one * diam / Mathf.Max(g.transform.lossyScale.x, 1e-6f);
        MaterialesSim.Pintar(g.GetComponent<Renderer>(), c, 0.85f);
        return g;
    }

    // Ruido que se repite sin costuras (para que no se vean "cuadros" en la textura)
    static float Sin(float fx, float fy, float esc, float s)
    {
        float a = Mathf.PerlinNoise(fx * esc + s, fy * esc + s);
        float b = Mathf.PerlinNoise((fx - 1f) * esc + s, fy * esc + s);
        float c = Mathf.PerlinNoise(fx * esc + s, (fy - 1f) * esc + s);
        float d = Mathf.PerlinNoise((fx - 1f) * esc + s, (fy - 1f) * esc + s);
        float r = Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        // compensa la pérdida de contraste en el centro
        float w = 1f / Mathf.Sqrt((1f - fx) * (1f - fx) + fx * fx) / Mathf.Sqrt((1f - fy) * (1f - fy) + fy * fy);
        return Mathf.Clamp01(0.5f + (r - 0.5f) * w);
    }

    // Textura con manchas (ruido) y venitas
    static Texture2D TexturaOrganica(Color baseC, Color oscuro, Color venas, float escala, float cantVenas, int semilla)
    {
        int n = 256;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.wrapMode = TextureWrapMode.Repeat;
        float s = semilla * 13.37f;
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x / (float)n, fy = y / (float)n;
                float m = Sin(fx, fy, escala, s) * 0.55f + Sin(fx, fy, escala * 3f, s + 3f) * 0.3f + Sin(fx, fy, escala * 9f, s + 7f) * 0.15f;
                Color c = Color.Lerp(oscuro, baseC, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((m - 0.2f) / 0.6f)));
                float v1 = Mathf.Abs(Sin(fx, fy, 5f, s * 2f) - 0.5f);
                float v2 = Mathf.Abs(Sin(fx, fy, 11f, s * 3f) - 0.5f);
                float vena = (Mathf.Clamp01(1f - v1 / 0.02f) + 0.5f * Mathf.Clamp01(1f - v2 / 0.015f)) * cantVenas;
                c = Color.Lerp(c, venas, Mathf.Clamp01(vena));
                px[y * n + x] = c;
            }
        t.SetPixels(px);
        t.Apply(true);
        return t;
    }

    // Mapa de relieve (normal map) a partir de ruido: le da textura "húmeda" a la superficie
    static Texture2D MapaNormal(float escala, float fuerza, int semilla)
    {
        int n = 256;
        float s = semilla * 7.77f;
        float[] h = new float[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x / (float)n, fy = y / (float)n;
                h[y * n + x] = Sin(fx, fy, escala, s) * 0.7f + Sin(fx, fy, escala * 3.3f, s + 5f) * 0.3f;
            }
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true, true);   // lineal
        t.wrapMode = TextureWrapMode.Repeat;
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = h[y * n + (x + 1) % n] - h[y * n + (x - 1 + n) % n];
                float dy = h[((y + 1) % n) * n + x] - h[((y - 1 + n) % n) * n + x];
                Vector3 nor = new Vector3(-dx * fuerza * 8f, -dy * fuerza * 8f, 1f).normalized;
                float r = nor.x * 0.5f + 0.5f, g = nor.y * 0.5f + 0.5f, b = nor.z * 0.5f + 0.5f;
                px[y * n + x] = new Color(r, g, b, r);   // funciona con los dos formatos de normal map
            }
        t.SetPixels(px);
        t.Apply(true);
        return t;
    }

    // ======================================================================
    //  CADA FRAME
    // ======================================================================
    void Update()
    {
        if (raiz == null) return;
        if (PanelTareas.Pausado || PanelTareas.EscribiendoNombre) return;
        float dt = Time.deltaTime;

        quemandoAlgo = false;
        foreach (HerramientaPinza h in HerramientaPinza.Todas)
            if (h != null && h.isActiveAndEnabled) Interactuar(h, dt);
        Zumbido(quemandoAlgo);

        Vesicula();
        Sangrar(dt);
        AnimarGotas(dt);
        AnimarHumo(dt);
        AnimarPuntos();
        tTextos -= dt;
        if (tTextos <= 0f) { ActualizarTextos(); tTextos = 0.15f; }   // no hace falta cada cuadro (más fluido)
    }

    float tTextos;
    bool quemandoAlgo;

    // ======================================================================
    //  FEEDBACK: sonidos
    // ======================================================================
    // Los sonidos los hace SonidosSim (el mismo sistema del entorno de Tareas)
    enum Snd { Ok, Error, Corte, Toque }
    static readonly object clipOk = Snd.Ok, clipError = Snd.Error, clipCorte = Snd.Corte, clipToque = Snd.Toque;

    void Sonar(object c, float vol = 1f)
    {
        if (!sonidos) return;
        switch ((Snd)c)
        {
            case Snd.Ok: SonidosSim.Ok(); break;
            case Snd.Error: SonidosSim.Error(); break;
            case Snd.Corte: SonidosSim.Corte(); break;
            case Snd.Toque: SonidosSim.Toque(); break;
        }
    }

    void Zumbido(bool on) { SonidosSim.Zumbido(on && sonidos); }


    // El cauterizador: daños van a "Sellar" mientras no termine, luego a "Sangrados"
    PasoCirugia PasoCauterio() { return pSellar.completada ? pSangrado : pSellar; }

    // La tarea en la que va el participante (la primera sin terminar)
    PasoCirugia PasoActual()
    {
        if (!pSellar.completada) return pSellar;
        if (!pCortar.completada) return pCortar;
        if (!pSangrado.completada) return pSangrado;
        return pExtraer;
    }

    void Interactuar(HerramientaPinza h, float dt)
    {
        EstadoHerr st;
        if (!estados.TryGetValue(h, out st)) { st = new EstadoHerr(); estados[h] = st; }

        Vector3 p = h.Punta();
        float contacto = 0.45f * u;

        Estructura vaso = null; float dv = float.MaxValue; Vector3 pv = Vector3.zero;
        foreach (Estructura e in estructuras)
        {
            if (e.cortada && !e.sangrando) continue;
            Vector3 q; float d = e.Distancia(p, out q) - e.radio;
            if (d < dv) { dv = d; vaso = e; pv = q; }
        }
        bool tocaVaso = vaso != null && dv < contacto;

        Sangrado sg = null;
        foreach (Sangrado s in sangrados)
            if (!s.sellado && Vector3.Distance(p, s.pos) < s.radio + contacto * 1.8f) { sg = s; break; }

        Collider org = null; float dOrg = float.MaxValue; Vector3 pOrg = p;
        foreach (Collider c in TodosLosTejidos())
        {
            if (c == null || !c.enabled) continue;
            Vector3 q = c.ClosestPoint(p);
            float d = Vector3.Distance(p, q);
            if (d < dOrg) { dOrg = d; org = c; pOrg = q; }
        }
        bool tocaOrg = org != null && dOrg < contacto * 0.6f;
        string nOrg = org != null && nombreOrgano.ContainsKey(org) ? nombreOrgano[org] : "órgano";

        // ----- Feedback de contacto -----
        int tipo = (tocaVaso || sg != null) ? 2 : (tocaOrg ? 1 : 0);   // 2 = algo que hay que tratar, 1 = órgano
        st.contacto = tipo;
        Sombra(st, p);
        bool toca = tipo > 0;
        if (toca && !st.tocando) Sonar(clipToque, 0.6f);   // "tac" al tocar
        st.tocando = toca;
        if (h.tipo == HerramientaPinza.Tipo.Cauterizador && h.Energizado && toca) quemandoAlgo = true;
        if (h.CorteTijeraEsteFrame) Sonar(clipCorte, 0.8f);

        switch (h.tipo)
        {
            case HerramientaPinza.Tipo.Agarre:
                // Apretar el hígado (u otro órgano que no sea la vesícula) con la pinza = lesión del tejido
                bool apretando = h.Pinza != null && !h.Pinza.Sosteniendo && h.Pinza.apertura <= 0.25f;
                if (apretando && tocaOrg && nOrg != "vesícula" && nOrg != "tejido de la cavidad")
                {
                    PasoCirugia pa = PasoActual();
                    pa.Empezar(); pa.Mover();
                    st.tDano += dt;
                    if (st.tDano > 0.35f && Time.time - st.tError > 1.5f)
                    {
                        pa.Mal(); st.tError = Time.time; st.tDano = 0f;
                        Marca(pOrg, p - pOrg, org.transform, new Color(0.3f, 0.05f, 0.08f), new Vector3(0.6f, 0.08f, 0.35f));
                        Mensaje("Error: estás apretando el " + nOrg + " con la pinza.", new Color(1f, 0.45f, 0.3f));
                    }
                }
                else st.tDano = Mathf.Max(0f, st.tDano - dt);
                break;

            case HerramientaPinza.Tipo.Cauterizador:
                if (!h.Energizado) { st.tDano = Mathf.Max(0f, st.tDano - dt); break; }
                if (sg != null)
                {
                    pSangrado.Empezar(); pSangrado.Mover();
                    sg.t += dt; Humear(p, dt);
                    if (sg.t > 0.7f) SellarSangrado(sg);
                }
                else if (tocaVaso && !vaso.cortada)
                {
                    pSellar.Empezar(); pSellar.Mover();
                    vaso.tSello += dt; Humear(p, dt);
                    PintarCerca(vaso, pv, 1.2f * u, Color.Lerp(vaso.color, cSellado, Mathf.Clamp01(vaso.tSello / 1.0f)));
                    if (!vaso.sellada && vaso.tSello > 1.0f)
                    {
                        vaso.sellada = true; vaso.puntoSello = pv;
                        pSellar.Ok();
                        Mensaje("Sellaste la " + vaso.nombre + ". Ahora córtala con la tijera en la parte sellada.", new Color(0.5f, 1f, 0.5f));
                    }
                }
                else if (tocaVaso && vaso.sangrando)
                {
                    pCortar.Mover();
                    vaso.tSello += dt; Humear(p, dt);
                    if (vaso.tSello > 0.6f)
                    {
                        vaso.sangrando = false;
                        if (!vaso.sellada) { vaso.sellada = true; vaso.puntoSello = pv; pSellar.Empezar(); }   // ya quedó sellado (tarde)
                        if (vaso.fuente != null) vaso.fuente.activa = false;
                        Mensaje("Detuviste el sangrado de la " + vaso.nombre + ".", new Color(0.5f, 1f, 0.5f));
                    }
                }
                else if (tocaOrg)
                {
                    PasoCirugia pc = PasoCauterio();
                    pc.Empezar(); pc.Mover();
                    st.tDano += dt; Humear(p, dt);
                    st.tMarca -= dt;
                    if (st.tMarca <= 0f) { Marca(pOrg, p - pOrg, org.transform, cQuemado, new Vector3(0.55f, 0.08f, 0.55f)); st.tMarca = 0.12f; }
                    if (st.tDano > 0.3f && Time.time - st.tError > 1.5f)
                    {
                        pc.Mal(); st.tError = Time.time; st.tDano = 0f;
                        Mensaje("Error: estás quemando el " + nOrg + ". Cauteriza solo los vasos y los sangrados.", new Color(1f, 0.45f, 0.3f));
                    }
                }
                break;

            case HerramientaPinza.Tipo.Tijera:
                if (!h.CorteTijeraEsteFrame) break;
                if (vaso != null && !vaso.cortada && dv < contacto * 1.6f) CortarVaso(vaso, pv);
                else if (dOrg < contacto * 0.9f)
                {
                    PasoCirugia pt = pSellar.completada && !pCortar.completada ? pCortar : PasoActual();
                    pt.Empezar(); pt.Mal();
                    Marca(pOrg, p - pOrg, org.transform, new Color(0.35f, 0.02f, 0.03f), new Vector3(1.0f, 0.1f, 0.25f));
                    Mensaje("Error: cortaste el " + nOrg + ". Corta solo la arteria y el conducto, en la parte sellada.", new Color(1f, 0.45f, 0.3f));
                }
                break;

        }
    }

    // Órganos + grasa + cavidad: todo lo que NO se debe cortar ni quemar
    IEnumerable<Collider> TodosLosTejidos()
    {
        foreach (Collider c in organos) yield return c;
        foreach (Collider c in otrosTejidos) yield return c;
    }

    // Sombra de la punta: un circulito oscuro debajo de la punta, más chico y oscuro mientras más cerca
    void Sombra(EstadoHerr st, Vector3 p)
    {
        if (!sombraDeLaPunta) { if (st.sombra != null) st.sombra.SetActive(false); return; }
        if (st.sombra == null)
        {
            st.sombra = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(st.sombra.GetComponent<Collider>());
            st.sombra.name = "SombraPunta";
            st.sombra.transform.SetParent(raiz.transform, true);
            st.rSombra = st.sombra.GetComponent<Renderer>();
            MaterialesSim.Transparente(st.rSombra, new Color(0f, 0f, 0f, 0.5f));
            st.rSombra.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Vector3 punto, normal;
        bool hay = Choca(p + Vector3.up * 0.05f * u, p + Vector3.down * 12f * u, out punto, out normal);
        if (!hay) { st.sombra.SetActive(false); return; }
        st.sombra.SetActive(true);
        float alto = Mathf.Max(0f, p.y - punto.y);
        float k = Mathf.Clamp01(alto / (6f * u));
        float d = Mathf.Lerp(0.35f, 1.4f, k) * u;
        st.sombra.transform.position = punto + normal * 0.04f * u;
        st.sombra.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
        st.sombra.transform.localScale = new Vector3(d, 0.02f * u, d);
        // negro = en el aire · amarillo = tocando órgano · verde = tocando lo que hay que tratar
        Color cs = st.contacto == 2 ? new Color(0.2f, 1f, 0.35f, 0.85f) : st.contacto == 1 ? new Color(1f, 0.85f, 0.2f, 0.8f) : new Color(0f, 0f, 0f, Mathf.Lerp(0.75f, 0.2f, k));
        // sin brillo propio (con "bloom" se veía como una bola de luz blanca)
        MaterialesSim.Pintar(st.rSombra, cs, 0f, st.contacto > 0 ? (Color)(cs * 0.25f) : Color.black);
        if (st.contacto > 0) st.sombra.transform.localScale = new Vector3(0.5f * u, 0.02f * u, 0.5f * u);
    }

    void CortarVaso(Estructura e, Vector3 punto)
    {
        pCortar.Empezar(); pCortar.Mover();
        GameObject cerca = null; float mejor = float.MaxValue;
        foreach (GameObject s in e.segmentos)
        {
            if (s == null || !s.activeSelf) continue;
            float d = Vector3.Distance(s.transform.position, punto);
            if (d < mejor) { mejor = d; cerca = s; }
        }
        if (cerca != null) cerca.SetActive(false);
        e.cortada = true;

        bool limpio = e.sellada && Vector3.Distance(punto, e.puntoSello) < 1.8f * u;
        if (limpio)
        {
            pCortar.Ok();
            Mensaje("Corte limpio de la " + e.nombre + ".", new Color(0.5f, 1f, 0.5f));
        }
        else
        {
            pCortar.Mal();
            e.sangrando = true; e.tSello = 0f;
            e.fuente = new Fuente { pos = punto, hasta = Time.time + 12f, cadaCuanto = 0.12f };
            fuentes.Add(e.fuente);
            Mensaje(e.sellada ? "Cortaste fuera de la parte sellada: ¡sangra! Cauterízala para detenerlo."
                              : "¡Sangrado! Hay que sellar con el cauterizador ANTES de cortar.", new Color(1f, 0.35f, 0.3f));
        }
    }

    void SellarSangrado(Sangrado sg)
    {
        sg.sellado = true;
        if (sg.fuente != null) sg.fuente.activa = false;
        MaterialesSim.Pintar(sg.esfera.GetComponent<Renderer>(), cQuemado, 0.2f, Color.black);
        sg.esfera.transform.localScale *= 0.8f;
        pSangrado.Ok();
        Mensaje("Sangrado controlado.", new Color(0.5f, 1f, 0.5f));
    }

    void PintarCerca(Estructura e, Vector3 punto, float radio, Color c)
    {
        foreach (GameObject s in e.segmentos)
            if (s != null && s.activeSelf && Vector3.Distance(s.transform.position, punto) < radio)
                MaterialesSim.Pintar(s.GetComponent<Renderer>(), c, 0.4f);
    }

    // ---------- Vesícula ----------
    void Vesicula()
    {
        if (vesicula == null) return;
        bool todoCortado = true;
        foreach (Estructura e in estructuras) if (!e.cortada) todoCortado = false;

        if (todoCortado && !vesiculaLibre)
        {
            vesiculaLibre = true;
            foreach (Transform t in vesicula.GetComponentsInChildren<Transform>()) t.tag = "Agarrable";
            Rigidbody rb = vesicula.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            rb.isKinematic = false;         // objeto físico como los cubos: la pinza la toma igual que a ellos
            rb.useGravity = true;
            rb.linearDamping = 3f; rb.angularDamping = 8f;   // pesadita y sin rodar (no se resbala)
            PhysicsMaterial pm = new PhysicsMaterial("Vesicula") { dynamicFriction = 1f, staticFriction = 1f, bounciness = 0f,
                                                                    frictionCombine = PhysicsMaterialCombine.Maximum, bounceCombine = PhysicsMaterialCombine.Minimum };
            foreach (Collider col in vesicula.GetComponentsInChildren<Collider>()) col.sharedMaterial = pm;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            foreach (Collider col in vesicula.GetComponentsInChildren<Collider>())
            {
                organos.Remove(col);
                solidos.Remove(col); ControlTrocar.Solidos.Remove(col);   // ya no frena la pinza: se agarra como un cubo
            }
            Mensaje("¡La vesícula está libre! Cambia a PINZA DE AGARRE, tómala y métela en la charola de riñón.", new Color(0.6f, 0.85f, 1f));
        }
        if (!vesiculaLibre || vesiculaExtraida) return;

        bool agarrada = vesicula.transform.GetComponentInParent<PinzaAgarre>() != null;

        // Ayuda para agarrarla: si una pinza de agarre está cerca (1 cm) y la cierras, la toma
        if (!agarrada)
        {
            Collider cv = vesicula.GetComponentInChildren<Collider>();
            Rigidbody rbv = vesicula.GetComponent<Rigidbody>();
            if (cv != null && rbv != null)
                foreach (HerramientaPinza h in HerramientaPinza.Todas)
                {
                    if (h == null || h.tipo != HerramientaPinza.Tipo.Agarre || h.Pinza == null || h.Pinza.Sosteniendo) continue;
                    Vector3 p = h.Punta();
                    Vector3 q = cv.ClosestPoint(p);
                    if (Vector3.Distance(q, p) < 1.0f * u && h.Pinza.TomarSiCerrada(rbv)) { agarrada = true; break; }
                }
        }
        // Al agarrarla se queda tal como estaba (no se gira ni se reacomoda), igual que los cubos
        vesiculaEnPinza = agarrada;
        if (agarrada) { pExtraer.Empezar(); pExtraer.Mover(); }
        Vector3 c = Limites(vesicula.GetComponentsInChildren<Renderer>()).center;
        // Cuenta solo si la soltaste, cayó ADENTRO de la charola y se quedó quieta ahí medio segundo
        Rigidbody rq = vesicula.GetComponent<Rigidbody>();
        bool quieta = rq == null || rq.isKinematic || rq.linearVelocity.sqrMagnitude < (2f * u) * (2f * u);
        if (!agarrada && quieta && DentroCharola(c)) tQuieta += Time.deltaTime; else tQuieta = 0f;
        // Si la soltó y quedó FUERA de la charola, avisa (una vez por cada vez que la suelta)
        if (!agarrada && quieta && !DentroCharola(c) && pExtraer.iniciada && !avisoFuera) { tFuera += Time.deltaTime; if (tFuera > 0.8f) { avisoFuera = true; pExtraer.Mal(); Mensaje("Error: la vesícula quedó FUERA de la charola. Vuelve a tomarla.", new Color(1f, 0.45f, 0.3f)); } }
        if (agarrada) { avisoFuera = false; tFuera = 0f; }
        if (tQuieta > 0.5f)
        {
            vesiculaExtraida = true;
            pExtraer.Ok();
            Mensaje("¡Vesícula extraída!", new Color(0.5f, 1f, 0.5f));
        }
        if (c.y < yPiso - 5f * u)
        {
            Rigidbody rb = vesicula.GetComponent<Rigidbody>();
            if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            vesicula.transform.SetPositionAndRotation(posIniVesicula + Vector3.up * u, rotIniVesicula);
        }
    }

    bool vesiculaEnPinza;

    // ---------- Sangre ----------
    void Sangrar(float dt)
    {
        foreach (Fuente f in fuentes)
        {
            if (!f.activa || Time.time > f.hasta) continue;
            f.tGota -= dt;
            if (f.tGota > 0f) continue;
            f.tGota = f.cadaCuanto * Random.Range(0.7f, 1.3f);
            if (gotas.Count > 120) continue;
            GameObject g = Esfera(f.pos, 0.28f * u, cSangre, null);
            gotas.Add(new Gota { g = g, v = new Vector3(Random.Range(-1f, 1f), Random.Range(0f, 1.5f), Random.Range(-1f, 1f)) * u * 3f });
        }
    }

    void AnimarGotas(float dt)
    {
        Vector3 grav = Vector3.down * 250f * u;
        for (int i = gotas.Count - 1; i >= 0; i--)
        {
            Gota d = gotas[i];
            if (d.g == null) { gotas.RemoveAt(i); continue; }
            d.v += grav * dt;
            Vector3 a = d.g.transform.position, b = a + d.v * dt;
            Vector3 punto, normal;
            bool choca = Choca(a, b, out punto, out normal);
            if (choca || b.y <= yPiso)
            {
                if (!choca) { punto = new Vector3(b.x, yPiso, b.z); normal = Vector3.up; }
                Encharcar(punto, normal);
                Destroy(d.g);
                gotas.RemoveAt(i);
                continue;
            }
            d.g.transform.position = b;
        }
    }

    bool Choca(Vector3 a, Vector3 b, out Vector3 punto, out Vector3 normal)
    {
        punto = Vector3.zero; normal = Vector3.up;
        Vector3 d = b - a; float l = d.magnitude;
        if (l < 1e-6f) return false;
        RaycastHit[] hits = Physics.RaycastAll(a, d / l, l, ~0, QueryTriggerInteraction.Ignore);
        float mejor = float.MaxValue; bool hay = false;
        foreach (RaycastHit h in hits)
        {
            if (h.collider.GetComponentInParent<PinzaAgarre>() != null) continue;
            if (h.distance < mejor) { mejor = h.distance; punto = h.point; normal = h.normal; hay = true; }
        }
        return hay;
    }

    void Encharcar(Vector3 punto, Vector3 normal)
    {
        foreach (Charco c in charcos)
        {
            if (c.g == null) continue;
            if (Vector3.Distance(c.g.transform.position, punto) < c.tam * 0.6f + 0.4f * u)
            {
                c.tam = Mathf.Min(c.max, c.tam + 0.12f * u);
                c.g.transform.localScale = new Vector3(c.tam, 0.04f * u, c.tam);
                return;
            }
        }
        if (charcos.Count > 40) return;
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(g.GetComponent<Collider>());
        g.name = "Charco";
        g.transform.SetParent(raiz.transform, true);
        g.transform.position = punto + normal * 0.03f * u;
        g.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
        float t = 0.35f * u;
        g.transform.localScale = new Vector3(t, 0.04f * u, t);
        MaterialesSim.Pintar(g.GetComponent<Renderer>(), cSangre, 0.95f);
        charcos.Add(new Charco { g = g, tam = t, max = 1.6f * u });
    }

    // ---------- Humo y marcas ----------
    void Humear(Vector3 p, float dt)
    {
        if (Random.value > dt * 30f || humos.Count > 80) return;
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(raiz.transform, true);
        g.transform.position = p + Random.insideUnitSphere * 0.15f * u;
        g.transform.localScale = Vector3.one * 0.12f * u;
        Renderer r = g.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        MaterialesSim.Transparente(r, new Color(0.6f, 0.58f, 0.56f, 0.45f));
        humos.Add(new Humo { g = g, t = 0f, r = r });
    }

    void AnimarHumo(float dt)
    {
        for (int i = humos.Count - 1; i >= 0; i--)
        {
            Humo h = humos[i];
            if (h.g == null) { humos.RemoveAt(i); continue; }
            h.t += dt;
            h.g.transform.position += (Vector3.up * 2.2f + new Vector3(Mathf.Sin(h.t * 9f + i), 0f, Mathf.Cos(h.t * 7f + i)) * 0.4f) * u * dt;
            // hilitos de humo: crecen poquito y luego se encogen (se ve bien aunque el render no haga transparencia)
            float k = h.t / 1.2f;
            float tam = (k < 0.35f ? Mathf.Lerp(0.15f, 0.55f, k / 0.35f) : Mathf.Lerp(0.55f, 0f, (k - 0.35f) / 0.65f)) * u;
            h.g.transform.localScale = Vector3.one * tam;
            float gris = Mathf.Lerp(0.55f, 0.75f, k);   // sale más oscuro y se aclara al subir
            MaterialesSim.Pintar(h.r, new Color(gris, gris * 0.98f, gris * 0.96f, Mathf.Lerp(0.5f, 0f, k)), 0f, Color.black);
            if (h.t > 1.2f) { Destroy(h.g); humos.RemoveAt(i); }
        }
    }

    void Marca(Vector3 punto, Vector3 normal, Transform padre, Color c, Vector3 tamCm)
    {
        if (normal.sqrMagnitude < 1e-8f) normal = Vector3.up;
        normal.Normalize();
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(g.GetComponent<Collider>());
        g.name = "Marca";
        g.transform.SetParent(raiz.transform, true);
        g.transform.position = punto;
        g.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        g.transform.localScale = tamCm * u;
        if (padre != null && vesicula != null && padre.IsChildOf(vesicula.transform)) g.transform.SetParent(padre, true);
        MaterialesSim.Pintar(g.GetComponent<Renderer>(), c, 0.3f);
        marcas.Add(g);
        if (marcas.Count > 150) { if (marcas[0] != null) Destroy(marcas[0]); marcas.RemoveAt(0); }
    }

    void AnimarPuntos()
    {
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
        foreach (Sangrado s in sangrados)
            if (!s.sellado && s.esfera != null)
                MaterialesSim.Pintar(s.esfera.GetComponent<Renderer>(), new Color(0.8f, 0.02f, 0.05f), 0.9f, new Color(1f, 0f, 0.05f) * (0.3f + 1.2f * p));
    }

    // ---------- Textos y avance de las 4 tareas ----------
    void ActualizarTextos()
    {
        if (pSellar == null) return;
        int sellos = 0, cortes = 0, sang = 0;
        foreach (Estructura e in estructuras) { if (e.sellada) sellos++; if (e.cortada) cortes++; }
        foreach (Sangrado s in sangrados) if (s.sellado) sang++;
        int nv = Mathf.Max(estructuras.Count, 1), ns = Mathf.Max(sangrados.Count, 1);

        pSellar.Fijar(sellos / (float)nv, sellos + "/" + nv + " vasos sellados");
        pCortar.Fijar(cortes / (float)nv, cortes + "/" + nv + " vasos cortados");
        pSangrado.Fijar(sang / (float)ns, sang + "/" + ns + " sangrados");
        pExtraer.Fijar(vesiculaExtraida ? 1f : 0f, vesiculaExtraida ? "vesícula extraída" : "pendiente");

        string ok = "<color=#66ff66>[listo]</color> ", no = "[  ] ";
        string lista =
            (sellos == nv ? ok : no) + "1. Sella con el CAUTERIZADOR la arteria (roja) y el conducto (verde)\n" +
            (cortes == nv ? ok : no) + "2. Córtalos con la TIJERA en la parte sellada\n" +
            (sang == ns ? ok : no) + "3. Sella los puntos de sangrado del hígado\n" +
            (vesiculaExtraida ? ok : no) + "4. Saca la vesícula con la PINZA DE AGARRE y métela en la charola de riñón\n" +
            "(C / M = cambiar instrumento · cauterizador: cierra la pinza para encenderlo)";
        foreach (PasoCirugia p in new[] { pSellar, pCortar, pSangrado, pExtraer }) p.instrucciones = lista;

        if (sellos == nv && sellos > 0) pSellar.Terminar();
        if (cortes == nv && cortes > 0) pCortar.Terminar();
        if (sang == ns && sang > 0) pSangrado.Terminar();
        if (vesiculaExtraida) pExtraer.Terminar();
        if (pSellar.completada && pCortar.completada && pSangrado.completada && pExtraer.completada && !completada)
            Mensaje("¡Cirugía completada!", new Color(0.5f, 1f, 0.5f));
    }

    void Mensaje(string m, Color c)
    {
        mensaje = m; colorMensaje = c; tMensaje = Time.time;
        bool bueno = c.g > c.r;                     // verde/azul = bien, rojo/naranja = error
        Sonar(bueno ? clipOk : clipError);
        if (!bueno) tFlash = Time.time;
    }

    float tFlash = -10f;

    void OnGUI()
    {
        // Destello rojo en las orillas de la pantalla cuando hay un error
        float f = 1f - (Time.time - tFlash) / 0.6f;
        if (f > 0f && !PanelTareas.EscribiendoNombre)
        {
            Color antes = GUI.color;
            GUI.color = new Color(1f, 0f, 0f, 0.35f * f);
            float g = 18f;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, g), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - g, Screen.width, g), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, 0, g, Screen.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(Screen.width - g, 0, g, Screen.height), Texture2D.whiteTexture);
            GUI.color = antes;
        }
        if (PanelTareas.EscribiendoNombre || Time.time - tMensaje > 3f || string.IsNullOrEmpty(mensaje)) return;
        GUIStyle s = new GUIStyle(GUI.skin.box) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        s.normal.textColor = colorMensaje;
        s.padding = new RectOffset(14, 14, 8, 8);
        float w = Mathf.Min(620f, Screen.width - 40f);
        float h = s.CalcHeight(new GUIContent(mensaje), w);
        GUI.Box(new Rect((Screen.width - w) / 2f, 54f, w, h), mensaje, s);
    }
}
