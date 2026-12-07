using UnityEngine;

// Hace que la pinza CORTE el tejido de la Tarea 4 y que lo pueda empujar.
public class TijeraCorte : MonoBehaviour
{
    public PinzaAgarre pinza;
    public Transform punta;                // si lo dejan vacío, busca el hijo "PuntoAgarre"
    public bool activa = true;
    public float umbralCerrada = 0.15f;    // apertura a la que corta
    public float umbralAbierta = 0.5f;     // hay que abrir más que esto para volver a cortar

    bool lista = true;

    void Start()
    {
        if (pinza == null) pinza = GetComponent<PinzaAgarre>();
        if (punta == null)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "PuntoAgarre") { punta = t; break; }
        }
        if (punta == null) punta = transform;
    }

    void Update()
    {
        if (!activa || pinza == null || PanelTareas.Pausado) return;   // en pausa no corta

        // ¿La punta está tocando algún tejido?
        TejidoCortable tocado = null;
        foreach (TejidoCortable t in TejidoCortable.Todos)
            if (t.Contiene(punta.position)) { tocado = t; break; }

        if (tocado != null) tocado.Presionar(punta.position);

        // Cortar al cerrar
        float a = pinza.apertura;
        if (a >= umbralAbierta) lista = true;
        if (lista && a <= umbralCerrada)
        {
            lista = false;
            if (tocado != null) { SonidosSim.Corte(); tocado.CortarEn(punta.position); }
        }
    }
}
