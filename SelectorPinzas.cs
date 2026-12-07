using UnityEngine;

// Control de DOS pinzas con el teclado.
public class SelectorPinzas : MonoBehaviour
{
    public enum Modo { AlMismoTiempo, UnaALaVez }
    public Modo modo = Modo.AlMismoTiempo;

    public ControlTrocar[] trocares;                       // si lo dejas vacío, los busca solo (izquierda primero)
    public string[] nombres = { "IZQUIERDA", "DERECHA" };
    public bool mostrarAyuda = true;

    [Header("Modo Una a la vez")]
    public KeyCode teclaCambiar = KeyCode.Tab;
    public int activo;

    LectorPinza[] lectores;

    // Teclas de cada pinza en modo "al mismo tiempo"
    // orden: izquierda, derecha, arriba, abajo, meter, sacar, giroA, giroB, cerrar
    static readonly KeyCode[] tecIzq = { KeyCode.A, KeyCode.D, KeyCode.W, KeyCode.S, KeyCode.Q, KeyCode.E, KeyCode.Z, KeyCode.X, KeyCode.Space };
    static readonly KeyCode[] tecDer = { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.RightShift, KeyCode.RightControl, KeyCode.Comma, KeyCode.Period, KeyCode.Return };
    // Teclas de siempre (modo una a la vez)
    static readonly KeyCode[] tecUna = { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.W, KeyCode.S, KeyCode.Q, KeyCode.E, KeyCode.Space };

    Modo modoAplicado;
    bool primeraVez = true;

    void Start()
    {
        if (trocares == null || trocares.Length == 0)
        {
            trocares = FindObjectsByType<ControlTrocar>(FindObjectsSortMode.None);
            // ordena de izquierda a derecha según su posición en la escena
            System.Array.Sort(trocares, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
        }
        lectores = FindObjectsByType<LectorPinza>(FindObjectsSortMode.None);
        AsignarTeclas();
    }

    void AsignarTeclas()
    {
        for (int i = 0; i < trocares.Length; i++)
        {
            KeyCode[] k = modo == Modo.UnaALaVez ? tecUna : (i == 0 ? tecIzq : tecDer);
            ControlTrocar c = trocares[i];
            if (c == null) continue;
            c.teclaIzquierda = k[0]; c.teclaDerecha = k[1];
            c.teclaArriba = k[2]; c.teclaAbajo = k[3];
            c.teclaMeter = k[4]; c.teclaSacar = k[5];
            c.teclaGiroA = k[6]; c.teclaGiroB = k[7];
            PinzaAgarre pz = Pinza(c);
            if (pz != null) pz.teclaCerrar = k[8];
        }
        modoAplicado = modo;
        primeraVez = false;
    }

    void Update()
    {
        if (trocares == null || trocares.Length == 0) return;
        if (primeraVez || modo != modoAplicado) AsignarTeclas();   

        if (modo == Modo.UnaALaVez && !PanelTareas.EscribiendoNombre && trocares.Length > 1 && Input.GetKeyDown(teclaCambiar))
            activo = (activo + 1) % trocares.Length;

        for (int i = 0; i < trocares.Length; i++)
        {
            if (trocares[i] == null) continue;
            bool recibe = modo == Modo.AlMismoTiempo || i == activo;
            trocares[i].recibirTeclado = recibe;

            PinzaAgarre pz = Pinza(trocares[i]);
            if (pz != null && !ControladaPorSensor(pz)) pz.usarTeclado = recibe;   // la que no recibe se queda como está
        }
    }

    static PinzaAgarre Pinza(ControlTrocar c)
    {
        return c != null && c.pinza != null ? c.pinza.GetComponent<PinzaAgarre>() : null;
    }

    bool ControladaPorSensor(PinzaAgarre pz)
    {
        foreach (LectorPinza l in lectores)
            if (l != null && l.isActiveAndEnabled && l.conectado && l.pinza == pz) return true;
        return false;
    }

    string Nombre(int i)
    {
        return (nombres != null && i < nombres.Length) ? nombres[i] : "PINZA " + (i + 1);
    }

    void OnGUI()
    {
        if (!mostrarAyuda || PanelTareas.EscribiendoNombre || trocares == null || trocares.Length < 2) return;

        string txt;
        if (modo == Modo.AlMismoTiempo)
            txt = "<b><color=#66e0ff>IZQ:</color></b> A/D W/S mover · Q/E meter-sacar · Z/X girar · Espacio cerrar" +
                  "      <b><color=#ffb366>DER:</color></b> Flechas mover · Shift der./Ctrl der. meter-sacar · ,/. girar · Enter cerrar";
        else
            txt = "Pinza activa: <b><color=#66e0ff>" + Nombre(activo) + "</color></b>    (" + teclaCambiar + " = cambiar)";

        GUIStyle s = new GUIStyle(GUI.skin.box) { fontSize = 14, richText = true, alignment = TextAnchor.MiddleCenter };
        s.normal.textColor = Color.white;
        s.padding = new RectOffset(12, 12, 6, 6);
        GUIContent c = new GUIContent(txt);
        Vector2 tam = s.CalcSize(c);
        GUI.Box(new Rect((Screen.width - tam.x) / 2f, Screen.height - tam.y - 10f, tam.x, tam.y), c, s);
    }
}
