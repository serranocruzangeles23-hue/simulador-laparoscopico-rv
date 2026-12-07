using UnityEngine;
using System.Collections.Generic;

// Eleccion de ENTORNO:
//   Tareas  = cubos, aros, esferas y corte de tejido (lo de siempre)
//   Cirugía = órganos (hígado, vesícula, riñón, intestino) para cortar, cauterizar y extraer la vesícula
[DefaultExecutionOrder(-100)]
public class EntornoSimulador : MonoBehaviour
{
    public enum Entorno { Tareas, Cirugia }
    public static Entorno Actual = Entorno.Tareas;
    public static EntornoSimulador Instancia;
    public static readonly string[] Nombres = { "Tareas de entrenamiento", "Tareas de Cirugía" };

    [Tooltip("Objetos que solo deben verse en 'Tareas' y que no se esconden solos (por ejemplo, si la caja morada no es hija de su tarea)")]
    public GameObject[] extrasTareas;

    readonly List<GameObject> objetosTareas = new List<GameObject>();
    readonly List<GameObject> objetosAgarrables = new List<GameObject>();   // cubos y aros (aunque se hayan salido de su tarea)
    TareaCirugia cirugia;

    void Awake()
    {
        Instancia = this;

        // Instrumento en cada pinza
        foreach (PinzaAgarre p in FindObjectsByType<PinzaAgarre>(FindObjectsSortMode.None))
            if (p.GetComponent<HerramientaPinza>() == null) p.gameObject.AddComponent<HerramientaPinza>();

        // Tareas que ya están en la escena
        foreach (TareaBase t in FindObjectsByType<TareaBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t is PasoCirugia) continue;
            if (t is TareaCirugia) cirugia = (TareaCirugia)t;
            else if (!objetosTareas.Contains(t.gameObject)) objetosTareas.Add(t.gameObject);
        }

        // Cubos y aros de las tareas
        foreach (GameObject g in objetosTareas)
            foreach (Rigidbody rb in g.GetComponentsInChildren<Rigidbody>(true))
                if (rb.CompareTag("Agarrable") || rb.GetComponent<AroFisico>() != null) objetosAgarrables.Add(rb.gameObject);

        // Entorno de cirugía
        if (cirugia == null)
        {
            GameObject g = new GameObject("Entorno_Cirugia");
            cirugia = g.AddComponent<TareaCirugia>();
        }
        Elegir(Entorno.Tareas);
    }

    public void Elegir(Entorno e)
    {
        Actual = e;
        bool tareas = e == Entorno.Tareas;
        foreach (GameObject g in objetosTareas) if (g != null) g.SetActive(tareas);
        foreach (GameObject g in objetosAgarrables)
        {
            if (g == null) continue;
            if (!tareas && g.GetComponentInParent<PinzaAgarre>() != null) continue;   // lo trae la pinza: lo suelta solo
            g.SetActive(tareas);
        }
        if (extrasTareas != null) foreach (GameObject g in extrasTareas) if (g != null) g.SetActive(tareas);
        if (cirugia != null) cirugia.gameObject.SetActive(!tareas);

        // Instrumento recomendado al entrar
        foreach (HerramientaPinza h in HerramientaPinza.Todas)
            if (h != null) h.Cambiar(HerramientaPinza.Tipo.Agarre);
    }
}
