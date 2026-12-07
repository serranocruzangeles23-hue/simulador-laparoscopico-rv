using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

// TAREA 4: CORTE DE TEJIDO CON SANGRADO 
public class TejidoCortable : MonoBehaviour
{
    public static readonly List<TejidoCortable> Todos = new List<TejidoCortable>();
    public enum Forma { Recta, Curva }

    [Header("Tamaño del tejido (antes de la escala del objeto)")]
    public float anchoTejido = 0.3f;
    public float fondoTejido = 0.15f;
    public float grosor = 0.01f;
    public float resolucion = 0.005f;   // tamaño de cada cuadrito de la malla (más chico = corte más fino)

    [Header("Línea guía (marcador quirúrgico)")]
    public Forma forma = Forma.Curva;
    public float amplitudCurva = 0.03f;
    public float ondas = 1f;
    public float margenLinea = 0.02f;   // espacio sin línea en cada orilla
    public float anchoLinea = 0.01f;    // tolerancia: qué tan cerca de la línea cuenta como correcto

    [Header("Corte")]
    public float radioCorte = 0.006f;     // tamaño de cada "tijeretazo"
    public float retraccion = 0.35f;      // qué tanto se abre la herida
    [Range(0.5f, 1f)] public float porcentajeMeta = 0.9f;   // % de la línea para completar

    [Header("Tejido blando")]
    public float margenContacto = 0.01f;  // qué tan cerca debe estar la punta para tocar el tejido
    public float radioPresion = 0.03f;
    public float hundimientoMax = 0.008f;
    public float velocidadRecuperacion = 8f;

    [Header("Colores")]
    public Color pielClara = new Color(0.93f, 0.62f, 0.6f);
    public Color pielOscura = new Color(0.78f, 0.42f, 0.42f);
    public Color colorVenas = new Color(0.55f, 0.15f, 0.3f);
    public Color colorMarcador = new Color(0.25f, 0.05f, 0.4f);
    public Color colorInterior = new Color(0.55f, 0.05f, 0.08f);
    public Color colorSangre = new Color(0.45f, 0f, 0.02f);

    [Header("Sangrado")]
    [Range(0.5f, 5f)] public float cantidadSangre = 3f;   // multiplica TODA la sangre (gotas, charco, tiempo)
    public bool latido = true;                            // la sangre sale a pulsos
    public float latidosPorMinuto = 80f;
    public int gotasCorrecto = 10;
    public int gotasError = 30;
    public float goteoCorrecto = 1.5f;   // segundos que sigue saliendo sangre
    public float goteoError = 4f;
    public float charcoMax = 0.03f;      // tamaño máximo de cada charco
    public bool charcoSeSeca = true;     // el charco desaparece poco a poco
    public float tiempoCharco = 6f;      // segundos que dura el charco antes de empezar a secarse
    public float velocidadSecado = 0.004f;

    [Header("Marcador en pantalla")]
    public bool mostrarMarcador = true;
    public KeyCode teclaReiniciar = KeyCode.R;

    [Header("Resultado (solo para ver)")]
    public int totalLinea;
    public int cortadasLinea;
    public int cortesBuenos;
    public int errores;
    public float tiempo;
    public bool completado;

    // ---- datos internos ----
    int nx, nz;                                   // número de cuadritos
    bool[,] cortada, enLinea;                     // por cuadrito
    float[,] hund, caida, retX, retZ;             // por vértice
    Mesh malla;
    MeshCollider colMalla;
    Material matPiel, matInterior, matSangre, matCharco;
    Transform contenedor;
    bool sucio;
    Vector3 presionLocal;
    int framePresion = -10;
    bool iniciado;
    float tInicio;

    class Charco { public Transform t; public float radio, objetivo, ultimo; public Vector2 xz; }
    readonly List<Charco> charcos = new List<Charco>();
    int capa;

    // Para el panel general de tareas (TareaCorte)
    public bool Iniciado { get { return iniciado; } }
    public float AvanceLinea
    {
        get { return totalLinea > 0 ? Mathf.Clamp01(cortadasLinea / (porcentajeMeta * totalLinea)) : 0f; }
    }
    public void Reiniciar() { Construir(); }

    void OnEnable() { if (!Todos.Contains(this)) Todos.Add(this); }
    void OnDisable() { Todos.Remove(this); }

    void Awake()
    {
        PrepararMateriales();
        Construir();
    }

    // =====================================================================
    //  GEOMETRÍA
    // =====================================================================
    float X(int i) { return -anchoTejido / 2f + i * anchoTejido / nx; }
    float Z(int j) { return -fondoTejido / 2f + j * fondoTejido / nz; }
    Vector2 CentroCelda(int c, int f) { return new Vector2((X(c) + X(c + 1)) / 2f, (Z(f) + Z(f + 1)) / 2f); }
    bool DentroDeLinea(float x) { return x >= -anchoTejido / 2f + margenLinea && x <= anchoTejido / 2f - margenLinea; }

    float ZLinea(float x)
    {
        if (forma == Forma.Recta) return 0f;
        return amplitudCurva * Mathf.Sin(x / anchoTejido * 2f * Mathf.PI * ondas);
    }

    Vector3 V(int i, int j)
    {
        return new Vector3(X(i) + retX[i, j], grosor + hund[i, j] + caida[i, j], Z(j) + retZ[i, j]);
    }

    void Construir()
    {
        if (contenedor != null) Destroy(contenedor.gameObject);
        charcos.Clear();
        capa = 0;
        contenedor = new GameObject("Tejido").transform;
        contenedor.SetParent(transform, false);

        nx = Mathf.Max(4, Mathf.RoundToInt(anchoTejido / resolucion));
        nz = Mathf.Max(4, Mathf.RoundToInt(fondoTejido / resolucion));
        cortada = new bool[nx, nz];
        enLinea = new bool[nx, nz];
        hund = new float[nx + 1, nz + 1];
        caida = new float[nx + 1, nz + 1];
        retX = new float[nx + 1, nz + 1];
        retZ = new float[nx + 1, nz + 1];

        totalLinea = 0; cortadasLinea = 0; cortesBuenos = 0; errores = 0;
        tiempo = 0f; iniciado = false; completado = false;

        for (int c = 0; c < nx; c++)
            for (int f = 0; f < nz; f++)
            {
                Vector2 p = CentroCelda(c, f);
                enLinea[c, f] = DentroDeLinea(p.x) && Mathf.Abs(p.y - ZLinea(p.x)) <= anchoLinea / 2f;
                if (enLinea[c, f]) totalLinea++;
            }

        // Músculo de abajo (se ve al cortar)
        GameObject piso = GameObject.CreatePrimitive(PrimitiveType.Cube);
        piso.name = "Musculo";
        piso.transform.SetParent(contenedor, false);
        piso.transform.localPosition = new Vector3(0f, -grosor * 0.25f, 0f);
        piso.transform.localScale = new Vector3(anchoTejido, grosor * 0.5f, fondoTejido);
        piso.GetComponent<Renderer>().sharedMaterial = matInterior;

        // Piel (malla que se corta y se deforma)
        GameObject go = new GameObject("Piel");
        go.transform.SetParent(contenedor, false);
        MeshFilter mf = go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new Material[] { matPiel, matInterior };
        malla = new Mesh { name = "PielTejido", indexFormat = IndexFormat.UInt32 };
        malla.MarkDynamic();
        mf.sharedMesh = malla;
        colMalla = go.AddComponent<MeshCollider>();

        ActualizarMalla(true);
        sucio = false;
    }

    void ActualizarMalla(bool tambienCollider)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triPiel = new List<int>();
        List<int> triInt = new List<int>();

        // Superficie de arriba
        for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
            {
                verts.Add(V(i, j));
                uvs.Add(new Vector2((float)i / nx, (float)j / nz));
            }

        for (int c = 0; c < nx; c++)
            for (int f = 0; f < nz; f++)
            {
                if (cortada[c, f]) continue;
                int a = f * (nx + 1) + c;
                int b = (f + 1) * (nx + 1) + c;
                int cc = (f + 1) * (nx + 1) + c + 1;
                int d = f * (nx + 1) + c + 1;
                triPiel.Add(a); triPiel.Add(b); triPiel.Add(cc);
                triPiel.Add(a); triPiel.Add(cc); triPiel.Add(d);
            }

        // Paredes de la herida y orillas del tejido
        for (int c = 0; c < nx; c++)
            for (int f = 0; f < nz; f++)
            {
                if (cortada[c, f]) continue;
                if (c == 0 || cortada[c - 1, f]) Pared(c, f, c, f + 1, verts, uvs, triInt);
                if (c == nx - 1 || cortada[c + 1, f]) Pared(c + 1, f, c + 1, f + 1, verts, uvs, triInt);
                if (f == 0 || cortada[c, f - 1]) Pared(c, f, c + 1, f, verts, uvs, triInt);
                if (f == nz - 1 || cortada[c, f + 1]) Pared(c, f + 1, c + 1, f + 1, verts, uvs, triInt);
            }

        malla.Clear();
        malla.SetVertices(verts);
        malla.SetUVs(0, uvs);
        malla.subMeshCount = 2;
        malla.SetTriangles(triPiel, 0);
        malla.SetTriangles(triInt, 1);
        malla.RecalculateNormals();
        malla.RecalculateBounds();

        if (tambienCollider)
        {
            colMalla.sharedMesh = null;
            colMalla.sharedMesh = malla;
        }
    }

    // Una pared vertical de dos caras (para que se vea desde ambos lados)
    void Pared(int i1, int j1, int i2, int j2, List<Vector3> verts, List<Vector2> uvs, List<int> tri)
    {
        Vector3 t1 = V(i1, j1), t2 = V(i2, j2);
        Vector3 b1 = new Vector3(t1.x, 0f, t1.z), b2 = new Vector3(t2.x, 0f, t2.z);
        for (int lado = 0; lado < 2; lado++)
        {
            int s = verts.Count;
            verts.Add(t1); verts.Add(t2); verts.Add(b2); verts.Add(b1);
            uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0, 0));
            if (lado == 0) { tri.Add(s); tri.Add(s + 1); tri.Add(s + 2); tri.Add(s); tri.Add(s + 2); tri.Add(s + 3); }
            else           { tri.Add(s); tri.Add(s + 2); tri.Add(s + 1); tri.Add(s); tri.Add(s + 3); tri.Add(s + 2); }
        }
    }

    // Los bordes de la herida se separan y caen un poco
    void RecalcularBordes()
    {
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                int n = 0, tot = 0;
                float sx = 0f, sz = 0f;
                for (int dc = -1; dc <= 0; dc++)
                    for (int df = -1; df <= 0; df++)
                    {
                        int c = i + dc, f = j + df;
                        if (c < 0 || f < 0 || c >= nx || f >= nz) continue;
                        tot++;
                        if (cortada[c, f])
                        {
                            n++;
                            Vector2 p = CentroCelda(c, f);
                            sx += p.x; sz += p.y;
                        }
                    }

                if (n > 0 && n < tot)
                {
                    Vector2 dir = new Vector2(X(i) - sx / n, Z(j) - sz / n);
                    if (dir.sqrMagnitude > 1e-10f) dir.Normalize();
                    retX[i, j] = dir.x * resolucion * retraccion;
                    retZ[i, j] = dir.y * resolucion * retraccion;
                    caida[i, j] = -grosor * 0.3f;
                }
                else
                {
                    retX[i, j] = 0f; retZ[i, j] = 0f; caida[i, j] = 0f;
                }
            }
    }

    // =====================================================================
    //  INTERACCIÓN (la llama TijeraCorte)
    // =====================================================================
    public bool Contiene(Vector3 mundo)
    {
        Vector3 p = transform.InverseTransformPoint(mundo);
        return Mathf.Abs(p.x) <= anchoTejido / 2f && Mathf.Abs(p.z) <= fondoTejido / 2f &&
               p.y <= grosor + margenContacto && p.y >= -grosor;
    }

    public void Presionar(Vector3 mundo)
    {
        presionLocal = transform.InverseTransformPoint(mundo);
        framePresion = Time.frameCount;
    }

    public void CortarEn(Vector3 mundo)
    {
        if (completado) return;
        Vector3 p = transform.InverseTransformPoint(mundo);
        float r = Mathf.Max(radioCorte, resolucion * 0.75f);
        float r2 = r * r;

        int cortadasAhora = 0, enLineaAhora = 0;
        for (int c = 0; c < nx; c++)
            for (int f = 0; f < nz; f++)
            {
                if (cortada[c, f]) continue;
                Vector2 cc = CentroCelda(c, f);
                float dx = cc.x - p.x, dz = cc.y - p.z;
                if (dx * dx + dz * dz > r2) continue;
                cortada[c, f] = true;
                cortadasAhora++;
                if (enLinea[c, f]) { enLineaAhora++; cortadasLinea++; }
            }
        if (cortadasAhora == 0) return;

        if (!iniciado) { iniciado = true; tInicio = Time.time; }

        bool bueno = enLineaAhora * 2 >= cortadasAhora;   // la mayoría del corte cayó en la línea
        if (bueno) cortesBuenos++; else errores++;

        RecalcularBordes();
        sucio = true;

        Vector3 punto = transform.TransformPoint(new Vector3(p.x, grosor, p.z));
        CrearSangre(punto, bueno ? gotasCorrecto : gotasError, bueno ? goteoCorrecto : goteoError);
        AgregarCharco(new Vector2(p.x, p.z), (bueno ? charcoMax * 0.35f : charcoMax * 0.7f) * cantidadSangre);

        if (totalLinea > 0 && cortadasLinea >= porcentajeMeta * totalLinea)
        {
            completado = true;
            tiempo = Time.time - tInicio;
            Debug.Log("TAREA DE CORTE COMPLETADA en " + tiempo.ToString("F1") + " s con " + errores + " errores");
        }
    }

    void Update()
    {
        if (iniciado && !completado) tiempo = Time.time - tInicio;
        if (Input.GetKeyDown(teclaReiniciar)) { Construir(); return; }

        // Tejido blando: se hunde donde presiona la pinza y regresa al soltar
        bool presionando = Time.frameCount - framePresion <= 1;
        float k = 1f - Mathf.Exp(-velocidadRecuperacion * Time.deltaTime);
        float prof = Mathf.Clamp(grosor - presionLocal.y, 0f, hundimientoMax);
        float rp2 = radioPresion * radioPresion;
        bool cambio = false;

        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float obj = 0f;
                if (presionando && prof > 0f)
                {
                    float dx = X(i) - presionLocal.x, dz = Z(j) - presionLocal.z;
                    float d2 = (dx * dx + dz * dz) / rp2;
                    if (d2 < 1f) { float w = 1f - d2; obj = -prof * w * w; }
                }
                float nuevo = Mathf.Lerp(hund[i, j], obj, k);
                if (Mathf.Abs(nuevo - hund[i, j]) > 1e-6f) { hund[i, j] = nuevo; cambio = true; }
            }

        if (cambio || sucio) { ActualizarMalla(sucio); sucio = false; }

        // Los charcos crecen poco a poco, llenan la herida y se desbordan sobre la piel
        float maxCharco = CharcoMaximo();
        for (int n = charcos.Count - 1; n >= 0; n--)
        {
            Charco ch = charcos[n];

            // Después de un rato sin cortar ahí, se empieza a secar
            if (charcoSeSeca && Time.time - ch.ultimo > tiempoCharco) ch.objetivo = 0f;

            // Nunca más grande que la orilla del tejido
            float meta = Mathf.Min(ch.objetivo, LimiteBorde(ch.xz));
            float vel = meta < ch.radio ? velocidadSecado : 0.006f * cantidadSangre;
            ch.radio = Mathf.MoveTowards(ch.radio, meta, Time.deltaTime * vel);

            if (ch.objetivo <= 0f && ch.radio <= 0.0005f)
            {
                Destroy(ch.t.gameObject);
                charcos.RemoveAt(n);
                continue;
            }

            ch.t.localScale = new Vector3(ch.radio * 2f, ch.radio * 2f, 1f);
            Vector3 lp = ch.t.localPosition;
            float lleno = Mathf.Clamp01(ch.radio / maxCharco);
            lp.y = 0.0004f + lleno * grosor * 1.05f + ch.t.GetSiblingIndex() * 0.00002f;
            ch.t.localPosition = lp;
        }
    }

    // =====================================================================
    //  SANGRE
    // =====================================================================
    float CharcoMaximo() { return charcoMax * Mathf.Max(1f, cantidadSangre * 0.6f); }

    // Distancia del charco a la orilla más cercana del tejido
    float LimiteBorde(Vector2 xz)
    {
        float d = Mathf.Min(anchoTejido / 2f - Mathf.Abs(xz.x), fondoTejido / 2f - Mathf.Abs(xz.y));
        return Mathf.Max(0.002f, d + resolucion * 0.5f);
    }

    void AgregarCharco(Vector2 xz, float crecer)
    {
        float max = CharcoMaximo();
        foreach (Charco ch in charcos)
        {
            if (Vector2.Distance(ch.xz, xz) < ch.objetivo * 0.7f + resolucion)
            {
                ch.objetivo = Mathf.Min(max, Mathf.Max(ch.objetivo, ch.radio) + crecer * 0.5f);
                ch.ultimo = Time.time;
                return;
            }
        }
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Charco";
        q.transform.SetParent(contenedor, false);
        capa++;
        q.transform.localPosition = new Vector3(xz.x, 0.0004f, xz.y);
        q.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Quaternion.Euler(90f, 0f, 0f);
        q.transform.localScale = new Vector3(0.0002f, 0.0002f, 1f);
        q.GetComponent<Renderer>().sharedMaterial = matCharco;
        charcos.Add(new Charco { t = q.transform, radio = 0.001f, objetivo = Mathf.Min(max, crecer), ultimo = Time.time, xz = xz });
    }

    void CrearSangre(Vector3 pos, int gotas, float goteo)
    {
        float esc = transform.lossyScale.x;
        gotas = Mathf.RoundToInt(gotas * cantidadSangre);
        goteo *= Mathf.Sqrt(cantidadSangre);

        GameObject go = new GameObject("Sangre");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(transform.up);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = Mathf.Max(0.1f, goteo);
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);   // las gotas se quedan un buen rato
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f * esc, 0.28f * esc);
        main.startSize = new ParticleSystem.MinMaxCurve(0.002f * esc, 0.007f * esc);
        main.startColor = Color.white;   // el color lo da el material
        main.gravityModifier = 0.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;

        var em = ps.emission;
        em.rateOverTime = goteo > 0f ? gotas * 0.5f : 0f;   // sigue saliendo poco a poco

        // Chorro inicial + pulsos como el latido del corazón
        List<ParticleSystem.Burst> b = new List<ParticleSystem.Burst>();
        b.Add(new ParticleSystem.Burst(0f, (short)Mathf.Min(gotas, 30000)));
        if (latido && goteo > 0.5f)
        {
            float intervalo = 60f / Mathf.Max(30f, latidosPorMinuto);
            int ciclos = Mathf.Max(1, Mathf.FloorToInt((goteo - intervalo) / intervalo));
            b.Add(new ParticleSystem.Burst(intervalo, (short)Mathf.Max(1, gotas / 3), ciclos, intervalo));
        }
        em.SetBursts(b.ToArray());

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 25f;
        sh.radius = resolucion * 0.5f * esc;

        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.dampen = 1f;
        col.bounce = 0f;
        col.radiusScale = 0.5f;

        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = matSangre;
        ps.Play();
        Destroy(go, main.duration + 11f);
    }

    // =====================================================================
    //  MATERIALES Y TEXTURAS (se generan solos)
    // =====================================================================
    void PrepararMateriales()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");

        matPiel = new Material(lit);
        matPiel.SetTexture("_BaseMap", TexturaPiel(out Texture2D normal));
        matPiel.SetColor("_BaseColor", Color.white);
        matPiel.SetFloat("_Smoothness", 0.75f);
        matPiel.SetTexture("_BumpMap", normal);
        matPiel.SetFloat("_BumpScale", 1f);
        matPiel.EnableKeyword("_NORMALMAP");

        matInterior = new Material(lit);
        matInterior.SetTexture("_BaseMap", TexturaInterior());
        matInterior.SetColor("_BaseColor", Color.white);
        matInterior.SetFloat("_Smoothness", 0.85f);

        matCharco = new Material(lit);
        matCharco.SetTexture("_BaseMap", TexturaCharco());
        matCharco.SetColor("_BaseColor", colorSangre);
        matCharco.SetFloat("_Smoothness", 0.95f);
        matCharco.SetFloat("_AlphaClip", 1f);
        matCharco.SetFloat("_Cutoff", 0.5f);
        matCharco.EnableKeyword("_ALPHATEST_ON");

        Shader sp = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sp == null) sp = Shader.Find("Universal Render Pipeline/Unlit");
        matSangre = new Material(sp);
        matSangre.SetColor("_BaseColor", colorSangre);
        matSangre.SetTexture("_BaseMap", Circulo());
        matSangre.SetFloat("_AlphaClip", 1f);
        matSangre.SetFloat("_Cutoff", 0.5f);
        matSangre.EnableKeyword("_ALPHATEST_ON");
    }

    Texture2D TexturaPiel(out Texture2D normal)
    {
        int w = 512, h = 256;
        Color[] col = new Color[w * h];
        float[] alt = new float[w * h];

        // Color base con manchitas y poros
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float n = Mathf.PerlinNoise(u * 6f + 3.1f, v * 3f + 1.7f) * 0.6f + Mathf.PerlinNoise(u * 40f, v * 20f) * 0.4f;
                col[y * w + x] = Color.Lerp(pielOscura, pielClara, n);
                alt[y * w + x] = n * 0.5f + Mathf.PerlinNoise(u * 120f, v * 60f) * 0.15f;
            }

        // Venitas
        System.Random rnd = new System.Random(7);
        for (int k = 0; k < 9; k++)
        {
            float px = rnd.Next(w), py = rnd.Next(h);
            float ang = (float)(rnd.NextDouble() * Mathf.PI * 2.0);
            float g = 0.6f + (float)rnd.NextDouble() * 1.2f;
            int largo = 120 + rnd.Next(250);
            for (int s = 0; s < largo; s++)
            {
                ang += ((float)rnd.NextDouble() - 0.5f) * 0.35f;
                px += Mathf.Cos(ang); py += Mathf.Sin(ang);
                for (int oy = -2; oy <= 2; oy++)
                    for (int ox = -2; ox <= 2; ox++)
                    {
                        int xx = Mathf.RoundToInt(px) + ox, yy = Mathf.RoundToInt(py) + oy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        float d = Mathf.Sqrt(ox * ox + oy * oy);
                        if (d > g) continue;
                        float a = 0.45f * (1f - d / (g + 0.5f));
                        col[yy * w + xx] = Color.Lerp(col[yy * w + xx], colorVenas, a);
                        alt[yy * w + xx] += a * 0.4f;
                    }
            }
        }

        // Línea punteada del marcador quirúrgico
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float lx = ((x + 0.5f) / w - 0.5f) * anchoTejido;
                float lz = ((y + 0.5f) / h - 0.5f) * fondoTejido;
                if (!DentroDeLinea(lx)) continue;
                float d = Mathf.Abs(lz - ZLinea(lx));
                bool trazo = Mathf.Repeat(lx, 0.008f) < 0.005f;
                if (d < resolucion * 0.45f && trazo)
                    col[y * w + x] = Color.Lerp(col[y * w + x], colorMarcador, 0.85f);
            }

        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        t.wrapMode = TextureWrapMode.Clamp;
        t.SetPixels(col);
        t.Apply();

        // Mapa de relieve (normal map) a partir de la altura
        normal = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
        normal.wrapMode = TextureWrapMode.Clamp;
        Color[] nc = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float hl = alt[y * w + Mathf.Max(x - 1, 0)], hr = alt[y * w + Mathf.Min(x + 1, w - 1)];
                float hd = alt[Mathf.Max(y - 1, 0) * w + x], hu = alt[Mathf.Min(y + 1, h - 1) * w + x];
                Vector3 nrm = new Vector3((hl - hr) * 6f, (hd - hu) * 6f, 1f).normalized;
                nc[y * w + x] = new Color(nrm.x * 0.5f + 0.5f, nrm.y * 0.5f + 0.5f, nrm.z * 0.5f + 0.5f, 1f);
            }
        normal.SetPixels(nc);
        normal.Apply();
        return t;
    }

    Texture2D TexturaInterior()
    {
        int n = 256;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        Color oscuro = colorInterior * 0.6f; oscuro.a = 1f;
        Color claro = colorInterior * 1.3f; claro.a = 1f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, v = (float)y / n;
                float f = Mathf.PerlinNoise(u * 3f, v * 40f) * 0.6f + Mathf.PerlinNoise(u * 25f, v * 25f) * 0.4f;  // fibras
                t.SetPixel(x, y, Color.Lerp(oscuro, claro, f));
            }
        t.Apply();
        return t;
    }

    Texture2D TexturaCharco()
    {
        int n = 128;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        t.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (n / 2f);
                float ang = Mathf.Atan2(dy, dx);
                float borde = 0.72f + 0.25f * Mathf.PerlinNoise(Mathf.Cos(ang) * 1.8f + 10f, Mathf.Sin(ang) * 1.8f + 10f);
                float g = Mathf.Lerp(0.75f, 1f, r);   // más oscuro al centro
                t.SetPixel(x, y, new Color(g, g, g, r < borde ? 1f : 0f));
            }
        t.Apply();
        return t;
    }

    Texture2D Circulo()
    {
        int n = 32;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        float r = n / 2f - 1f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                t.SetPixel(x, y, d <= r ? Color.white : new Color(1f, 1f, 1f, 0f));
            }
        t.Apply();
        return t;
    }

    // =====================================================================
    //  MARCADOR EN PANTALLA
    // =====================================================================
    void OnGUI()
    {
        if (!mostrarMarcador) return;
        GUIStyle s = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft };
        s.normal.textColor = Color.white;

        int pct = totalLinea > 0 ? Mathf.RoundToInt(100f * cortadasLinea / totalLinea) : 0;
        int cortes = cortesBuenos + errores;
        int precision = cortes > 0 ? Mathf.RoundToInt(100f * cortesBuenos / cortes) : 100;

        string txt = "TAREA: CORTE\n" +
                     "Avance: " + pct + "%  (meta " + Mathf.RoundToInt(porcentajeMeta * 100f) + "%)\n" +
                     "Precisión: " + precision + "%   Errores: " + errores + "\n" +
                     "Tiempo: " + tiempo.ToString("F1") + " s";
        if (completado) txt += "\n¡COMPLETADO!";
        txt += "\n(" + teclaReiniciar + " = reiniciar)";

        GUI.Box(new Rect(10, 10, 270, completado ? 128 : 110), txt, s);
    }

    // =====================================================================
    //  GUÍA EN LA ESCENA (sin Play)
    // =====================================================================
    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.5f, 0.6f);
        Gizmos.DrawWireCube(new Vector3(0f, grosor * 0.5f, 0f), new Vector3(anchoTejido, grosor, fondoTejido));

        Gizmos.color = Color.yellow;
        float x0 = -anchoTejido / 2f + margenLinea, x1 = anchoTejido / 2f - margenLinea;
        int pasos = 40;
        Vector3 prev = new Vector3(x0, grosor * 1.2f, ZLinea(x0));
        for (int i = 1; i <= pasos; i++)
        {
            float x = Mathf.Lerp(x0, x1, (float)i / pasos);
            Vector3 p = new Vector3(x, grosor * 1.2f, ZLinea(x));
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
