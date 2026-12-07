using UnityEngine;

// TAREA 4: corte de tejido. Conecta TejidoCortable con el panel de resultados.
public class TareaCorte : TareaBase
{
    public TejidoCortable tejido;

    int ultimosAciertos, ultimosErrores;

    protected override string NombrePorDefecto { get { return "Corte de tejido"; } }

    void Start()
    {
        if (tejido == null) tejido = GetComponentInChildren<TejidoCortable>();
        if (tejido == null) { Debug.LogWarning("TareaCorte: no encontré TejidoCortable."); return; }
        tejido.mostrarMarcador = false;            // ahora lo muestra el panel general
        tejido.teclaReiniciar = KeyCode.None;      // la R la maneja el panel general
    }

    void Update()
    {
        if (tejido == null) return;

        if (tejido.Iniciado && !iniciada) Iniciar();

        if (tejido.cortesBuenos > aciertos) SonidosSim.Ok();
        if (tejido.errores > errores) SonidosSim.Error();
        aciertos = tejido.cortesBuenos;
        errores = tejido.errores;
        if (aciertos != ultimosAciertos || errores != ultimosErrores) Actividad();
        ultimosAciertos = aciertos; ultimosErrores = errores;

        avance = tejido.AvanceLinea;
        detalleAvance = Mathf.FloorToInt(avance * 100f + 0.001f) + "% de la línea";

        if (tejido.completado || (tejido.Iniciado && avance >= 0.99f)) Completar();
    }

    protected override void ReiniciarTarea()
    {
        if (tejido != null) tejido.Reiniciar();
        ultimosAciertos = 0; ultimosErrores = 0;
    }
}
