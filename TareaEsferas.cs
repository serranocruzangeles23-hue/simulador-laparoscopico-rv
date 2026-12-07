using UnityEngine;

// TAREA 3: tocar las esferas.
// Empieza al tocar la primera esfera.
public class TareaEsferas : TareaBase
{
    public EsferaTocable[] esferas;
    public bool enOrden = true;

    [Header("Orden de las luces")]
    public bool ordenAleatorio = true;        // van en orden por nombre (Esfera1, Esfera2...)
    public bool evitarVecinas = true;         // la que sigue no puede estar junto a la anterior
    public bool mezclarPosiciones = false;    // además intercambia los lugares de las esferas

    int siguiente;
    Vector3[] posOriginales;

    protected override string NombrePorDefecto { get { return "Tocar esferas"; } }

    void Start()
    {
        if (esferas == null || esferas.Length == 0)
            esferas = GetComponentsInChildren<EsferaTocable>();
        System.Array.Sort(esferas, (a, b) => string.CompareOrdinal(a.name, b.name));

        posOriginales = new Vector3[esferas.Length];
        for (int i = 0; i < esferas.Length; i++) posOriginales[i] = esferas[i].transform.position;

        foreach (EsferaTocable e in esferas)
        {
            e.puedeTocarse = Permitido;
            e.alIntentar = Intento;
        }
        NuevoOrden();
        siguiente = 0;
        Resaltar();
    }

    // ----- Orden nuevo cada juego -----
    void NuevoOrden()
    {
        if (esferas == null || posOriginales == null) return;   // todavía no arranca
        int n = esferas.Length;
        if (n < 2) return;

        if (mezclarPosiciones)
        {
            Vector3[] p = (Vector3[])posOriginales.Clone();
            Barajar(p);
            for (int i = 0; i < n; i++) esferas[i].transform.position = p[i];
        }
        else
        {
            for (int i = 0; i < n; i++) esferas[i].transform.position = posOriginales[i];
        }

        if (!ordenAleatorio)
        {
            System.Array.Sort(esferas, (a, b) => string.CompareOrdinal(a.name, b.name));
            return;
        }

        // Distancia entre esferas vecinas (la más corta entre dos esferas)
        float vecina = float.MaxValue;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                vecina = Mathf.Min(vecina, Vector3.Distance(esferas[i].transform.position, esferas[j].transform.position));
        float minSalto = vecina * 1.6f;   // la siguiente debe estar al menos a "1.6 vecinas" de distancia

        // Intenta varias veces un orden donde nunca sigan dos esferas pegadas
        EsferaTocable[] mejor = (EsferaTocable[])esferas.Clone();
        for (int intento = 0; intento < 300; intento++)
        {
            EsferaTocable[] o = (EsferaTocable[])esferas.Clone();
            Barajar(o);
            if (!evitarVecinas || OrdenDisperso(o, minSalto)) { mejor = o; break; }
            mejor = o;
        }
        esferas = mejor;
    }

    static bool OrdenDisperso(EsferaTocable[] o, float minSalto)
    {
        for (int i = 1; i < o.Length; i++)
            if (Vector3.Distance(o[i - 1].transform.position, o[i].transform.position) < minSalto) return false;
        return true;
    }

    static void Barajar<T>(T[] a)
    {
        for (int i = a.Length - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            T t = a[i]; a[i] = a[j]; a[j] = t;
        }
    }

    bool Permitido(EsferaTocable e)
    {
        if (!enOrden) return true;
        return siguiente < esferas.Length && e == esferas[siguiente];
    }

    void Intento(EsferaTocable e, bool ok)
    {
        if (ok) Acierto(); else Error();
        while (siguiente < esferas.Length && esferas[siguiente].Tocada) siguiente++;
        Resaltar();
    }

    void Resaltar()
    {
        for (int i = 0; i < esferas.Length; i++)
            esferas[i].Resaltar(enOrden && i == siguiente && !completada);
    }

    void Update()
    {
        if (esferas.Length == 0) return;
        int n = 0;
        foreach (EsferaTocable e in esferas) if (e.Tocada) n++;
        avance = (float)n / esferas.Length;
        detalleAvance = n + "/" + esferas.Length + " esferas";
        if (iniciada && n == esferas.Length) { Completar(); Resaltar(); }
    }

    protected override void ReiniciarTarea()
    {
        if (esferas == null) return;
        foreach (EsferaTocable e in esferas) e.Reiniciar();
        NuevoOrden();
        siguiente = 0;
        Resaltar();
    }
}
