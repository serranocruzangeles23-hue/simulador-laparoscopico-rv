using UnityEngine;
using System.IO;
using System.Globalization;

// Base para TODAS las tareas: lleva el avance, aciertos, errores, precisión y tiempo.
public abstract class TareaBase : MonoBehaviour
{
    [Header("Tarea")]
    public string nombreTarea = "";
    public bool mostrarEnPanel = true;
    [TextArea(2, 4)] public string instrucciones = "";   // si lo dejas vacío, se pone una por defecto

    [Header("Resultado (solo para ver)")]
    public bool iniciada;
    public bool completada;
    public float tiempo;
    [Range(0f, 1f)] public float avance;
    public int aciertos;
    public int errores;
    public string detalleAvance = "";
    public float recorridoIzq;    // cm que recorrió la punta de la pinza izquierda en esta tarea
    public float recorridoDer;    // cm que recorrió la punta de la pinza derecha en esta tarea
    [HideInInspector] public float ultimaActividad = -999f;

    public float RecorridoTotal { get { return recorridoIzq + recorridoDer; } }

    float tInicio;

    // Precisión mientras juegan (0 si todavía no hay intentos)
    public float Precision
    {
        get { int t = aciertos + errores; return t > 0 ? 100f * aciertos / t : 0f; }
    }

    // Precisión para los resultados finales: la real si se inició; 0 si ni se empezó
    public float PrecisionFinal
    {
        get { return iniciada ? Precision : 0f; }
    }

    public string Estado
    {
        get { return completada ? "Completada" : iniciada ? "Incompleta" : "No iniciada"; }
    }

    protected abstract string NombrePorDefecto { get; }
    protected abstract void ReiniciarTarea();

    protected virtual void Awake()
    {
        if (string.IsNullOrEmpty(nombreTarea)) nombreTarea = NombrePorDefecto;
        if (string.IsNullOrEmpty(instrucciones)) instrucciones = InstruccionesPorDefecto();
    }

    string InstruccionesPorDefecto()
    {
        switch (GetType().Name)
        {
            case "TareaCubos":
                return "Agarra cada cubo con la pinza y suéltalo dentro de la caja morada.\n" +
                       "Empieza al agarrar el primer cubo. Termina con todos los cubos dentro.";
            case "TareaAros":
                return "Toma cada aro y mételo en uno de los postes.\n" +
                       "Empieza al agarrar el primer aro. Termina con todos los aros en postes.";
            case "TareaEsferas":
                return "Toca con la punta de la pinza la esfera que parpadea en amarillo.\n" +
                       "Tócalas en orden: si tocas otra, cuenta como error.";
            case "TareaCorte":
                return "Corta siguiendo la línea punteada morada: acerca la punta y cierra la pinza.\n" +
                       "Cortar fuera de la línea cuenta como error y sangra más.";
            default:
                return "Completa la tarea con la pinza.";
        }
    }

    protected virtual void LateUpdate()
    {
        if (iniciada && !completada) tiempo = Time.time - tInicio;
    }

    protected void Iniciar()
    {
        if (iniciada) return;
        iniciada = true;
        tInicio = Time.time;
        Actividad();
    }

    protected void Actividad() { ultimaActividad = Time.time; }
    // Las tareas que tienen sus propios sonidos (cirugía) lo ponen en true
    protected virtual bool SonidosPropios { get { return false; } }

    protected void Acierto() { Iniciar(); aciertos++; Actividad(); if (!SonidosPropios) SonidosSim.Ok(); }
    protected void Error() { Iniciar(); errores++; Actividad(); if (!SonidosPropios) SonidosSim.Error(); }

    protected void Completar()
    {
        if (completada) return;
        completada = true;
        SonidosSim.Completar();
        tiempo = Time.time - tInicio;
        avance = 1f;
        Actividad();
        Debug.Log("TAREA COMPLETADA: " + nombreTarea + " en " + tiempo.ToString("F1") + " s, precisión " +
                  Precision.ToString("F0") + "%, errores " + errores);
        RegistroResultados.Guardar(this);
    }

    public void Reiniciar()
    {
        iniciada = false; completada = false;
        tiempo = 0f; avance = 0f; aciertos = 0; errores = 0;
        recorridoIzq = 0f; recorridoDer = 0f;
        detalleAvance = "";
        ReiniciarTarea();
        Actividad();
    }

    // Ayudas para buscar objetos 
    protected Transform BuscarHijo(string contiene)
    {
        contiene = contiene.ToLower();
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t != transform && t.name.ToLower().Contains(contiene)) return t;
        return null;
    }

    public static Bounds BoundsDe(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}

// Guarda cada tarea terminada en un archivo CSV (se abre con Excel)
// Queda en la carpeta del proyecto:  SIMULACION TAREAS/Resultados/resultados.csv
public static class RegistroResultados
{
    public static bool activo = true;
    public static string participante = "Sin nombre";
    public static string control = "Teclado";

    const string Encabezado = "Fecha,Hora,Participante,Control,Tarea,Tiempo_s,Aciertos,Errores,Precision_pct," +
                              "Recorrido_izq_cm,Recorrido_der_cm,Recorrido_total_cm";

    // Carpeta de resultados:
    //  - En Unity: junto a Assets          -> SIMULACION TAREAS/Resultados
    //  - En el programa (.exe): junto al .exe -> Simulador_Build/Resultados
    //  - Si ahí no se puede escribir (ej. "Archivos de programa"): Documentos/Simulador Laparoscopico/Resultados
    static string carpeta;

    public static string Carpeta
    {
        get
        {
            if (carpeta != null) return carpeta;
            string junto = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Resultados"));
            if (SePuedeEscribir(junto)) carpeta = junto;
            else
            {
                string docs = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                carpeta = Path.Combine(docs, "Simulador Laparoscopico", "Resultados");
                Directory.CreateDirectory(carpeta);
            }
            return carpeta;
        }
    }

    public static string Ruta
    {
        get { return Path.Combine(Carpeta, "resultados.csv"); }
    }

    static bool SePuedeEscribir(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string prueba = Path.Combine(dir, ".prueba_escritura");
            File.WriteAllText(prueba, "ok");
            File.Delete(prueba);
            return true;
        }
        catch { return false; }
    }

    public static void Guardar(TareaBase t)
    {
        if (!activo) return;
        try
        {
            string ruta = Ruta;
            Directory.CreateDirectory(Path.GetDirectoryName(ruta));

            // Si el archivo es de una versión anterior (otras columnas), lo guarda aparte
            if (File.Exists(ruta))
            {
                string primera;
                using (StreamReader r = new StreamReader(ruta)) primera = r.ReadLine();
                if (primera == null || primera.Trim('﻿', ' ') != Encabezado)
                {
                    string viejo = Path.Combine(Path.GetDirectoryName(ruta),
                        "resultados_anterior_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                    File.Move(ruta, viejo);
                    Debug.Log("El archivo anterior se guardó como: " + viejo);
                }
            }

            bool nuevo = !File.Exists(ruta);
            CultureInfo ci = CultureInfo.InvariantCulture;
            using (StreamWriter w = new StreamWriter(ruta, true, System.Text.Encoding.UTF8))
            {
                if (nuevo) w.WriteLine(Encabezado);
                w.WriteLine(System.DateTime.Now.ToString("yyyy-MM-dd") + "," +
                            System.DateTime.Now.ToString("HH:mm:ss") + "," +
                            participante.Replace(",", " ") + "," +
                            control + "," +
                            t.nombreTarea.Replace(",", " ") + "," +
                            t.tiempo.ToString("F2", ci) + "," +
                            t.aciertos + "," + t.errores + "," +
                            t.Precision.ToString("F1", ci) + "," +
                            t.recorridoIzq.ToString("F1", ci) + "," +
                            t.recorridoDer.ToString("F1", ci) + "," +
                            t.RecorridoTotal.ToString("F1", ci));
            }
            Debug.Log("Resultado guardado en: " + ruta);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("No se pudo guardar el resultado: " + e.Message);
        }
    }
}
