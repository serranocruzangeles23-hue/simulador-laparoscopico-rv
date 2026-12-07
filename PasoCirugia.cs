using UnityEngine;

// Cada una de las 4 tareas de la cirugía (para que tengan su propio tiempo y resultados).
// La maneja TareaCirugia.
public class PasoCirugia : TareaBase
{
    [HideInInspector] public TareaCirugia coordinador;
    [TextArea(1, 3)] public string ayuda = "";   // texto corto para la pantalla de ayuda
    protected override string NombrePorDefecto { get { return "Cirugía"; } }

    protected override bool SonidosPropios { get { return true; } }

    public void Empezar() { Iniciar(); }
    public void Mover() { Actividad(); }
    public void Ok() { if (!completada) Acierto(); }
    public void Mal() { if (!completada) Error(); }
    public void Terminar() { if (iniciada && !completada) Completar(); }
    public void Fijar(float av, string detalle) { if (!completada) avance = av; detalleAvance = detalle; }

    protected override void ReiniciarTarea()
    {
        if (coordinador != null) coordinador.ReiniciarDesdePaso();
    }
}
