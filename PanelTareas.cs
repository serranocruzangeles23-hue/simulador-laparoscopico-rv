using UnityEngine;
using System.IO;
using System.Text;

// Panel de resultados de TODAS las tareas.
public class PanelTareas : MonoBehaviour
{
    // true mientras hay un menú abierto (otros scripts lo revisan para no reaccionar a las teclas)
    public static bool EscribiendoNombre;
    // true mientras el juego está en PAUSA (las pinzas no mueven nada)
    public static bool Pausado;

    [Header("Participante")]
    public bool pedirNombre = true;
    public string participante = "";

    [Header("Teclas")]
    public KeyCode teclaReiniciar = KeyCode.R;
    public KeyCode teclaReiniciarTodo = KeyCode.T;   // sin teclas F (en laptop son brillo, volumen...)
    public KeyCode teclaNuevoJugador = KeyCode.N;
    public KeyCode teclaTerminar = KeyCode.F;
    public KeyCode teclaSalir = KeyCode.Escape;
    public KeyCode teclaAyuda = KeyCode.H;
    public KeyCode teclaPausa = KeyCode.P;

    [Header("Entornos")]
    public bool elegirEntornoAlEmpezar = true;   // después del nombre: Tareas o Cirugía

    [Header("Instrucciones")]
    public bool mostrarAyudaAlEmpezar = true;
    public float distanciaInstruccion = 0.4f;   // qué tan cerca debe estar la pinza para ver la instrucción de una tarea

    [Header("Distancia recorrida")]
    public float cmPorUnidad = 15f;             // 1 unidad de Unity = 15 cm (ajústalo midiendo tu caja real)

    [Header("Opciones")]
    public bool guardarResultadosCSV = true;
    public float segundosMensajeFinal = 6f;
    public float esperaPantallaFinal = 2.5f;   // segundos para ver el "¡COMPLETADA!" antes de la pantalla final
    public int tamanoLetra = 16;

    enum Pantalla { Nombre, Jugando, Final, Resultados, Salir, Ayuda, Calibracion, Pausa, Entorno, Terminar }
    Pantalla pantalla = Pantalla.Jugando;
    Pantalla pantallaAntesDeSalir;
    Pantalla pantallaAntesDeTerminar;

    TareaBase[] tareas;
    LectorPinza[] lectores;
    string nombreEscrito = "";
    bool enfocar;
    float tTodasCompletas = -1f;
    string mensajeReporte = "";
    string ultimoReporte = "";

    // Pinzas (izquierda primero) y sus puntas
    ControlTrocar[] trocares;
    Transform[] puntas;
    Vector3[] ultimaPos;
    Bounds[] zonas;   // zona de cada tarea (para mostrar su instrucción al acercarse)
    readonly System.Collections.Generic.HashSet<LectorPinza> yaCalibrados = new System.Collections.Generic.HashSet<LectorPinza>();

    bool entornoDesdePausa;
    Vector2 scrollAyuda;

    void Awake()
    {
        // Las teclas F de la laptop son brillo/volumen: si quedaron guardadas, se cambian
        if (teclaAyuda == KeyCode.F1) teclaAyuda = KeyCode.H;
        if (teclaReiniciarTodo == KeyCode.F5) teclaReiniciarTodo = KeyCode.T;
        if (esperaPantallaFinal < segundosLetrero + 0.3f) esperaPantallaFinal = segundosLetrero + 0.3f;   // que se alcance a ver el letrero de la última tarea

        // Selector de entornos e instrumentos (se agrega solo)
        if (FindAnyObjectByType<EntornoSimulador>() == null) gameObject.AddComponent<EntornoSimulador>();
    }

    // Tarea que se muestra en resultados: la del entorno actual, o una que ya se empezó
    static bool Visible(TareaBase t)
    {
        return t != null && t.mostrarEnPanel && (t.gameObject.activeInHierarchy || t.iniciada);
    }

    // Tarea del entorno que está abierto ahorita
    static bool EnEntorno(TareaBase t)
    {
        return t != null && t.mostrarEnPanel && t.gameObject.activeInHierarchy;
    }

 
    void Start()
    {
        tareas = FindObjectsByType<TareaBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        System.Array.Sort(tareas, (a, b) => string.CompareOrdinal(a.gameObject.name, b.gameObject.name));
        lectores = FindObjectsByType<LectorPinza>(FindObjectsSortMode.None);
        RegistroResultados.activo = guardarResultadosCSV;

        // Pinzas ordenadas de izquierda a derecha y la punta (PuntoAgarre) de cada una
        trocares = FindObjectsByType<ControlTrocar>(FindObjectsSortMode.None);
        System.Array.Sort(trocares, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
        puntas = new Transform[trocares.Length];
        ultimaPos = new Vector3[trocares.Length];
        for (int i = 0; i < trocares.Length; i++)
        {
            Transform raiz = trocares[i].pinza != null ? trocares[i].pinza : trocares[i].transform;
            puntas[i] = raiz;
            foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true))
                if (t.name == "PuntoAgarre") { puntas[i] = t; break; }
            ultimaPos[i] = puntas[i].position;
        }

        zonas = new Bounds[tareas.Length];
        for (int i = 0; i < tareas.Length; i++) zonas[i] = TareaBase.BoundsDe(tareas[i].transform);
        Debug.Log("PanelTareas: " + tareas.Length + " tareas. Resultados en: " + RegistroResultados.Ruta);

        nombreEscrito = PlayerPrefs.GetString("ultimo_participante", "");
        if (pedirNombre) AbrirNombre();
        else
        {
            participante = string.IsNullOrEmpty(participante) ? "Sin nombre" : participante;
            RegistroResultados.participante = participante;
        }
    }

    void OnDestroy()
    {
        EscribiendoNombre = false;
        Pausado = false;
        Time.timeScale = 1f;
    }

    void Bloquear(bool b)
    {
        EscribiendoNombre = b;
        Time.timeScale = b ? 0f : 1f;   // pausa mientras hay un menú abierto
        Pausado = b && pantalla == Pantalla.Pausa;
    }

    // Pausa 
    void Pausar()
    {
        if (pantalla != Pantalla.Jugando) return;
        pantalla = Pantalla.Pausa;
        Bloquear(true);
    }

    void Continuar()
    {
        pantalla = Pantalla.Jugando;
        Bloquear(false);
    }

    void AbrirNombre() { pantalla = Pantalla.Nombre; enfocar = true; Bloquear(true); }
    void AbrirFinal()
    {
        pantalla = Pantalla.Final; mensajeReporte = ""; Bloquear(true);
        // Confeti solo en la pantalla de "¡FELICIDADES!" (cuando completaste todo)
        int total, completas; float tt, pp; int ee;
        Resumen(out total, out completas, out tt, out pp, out ee);
        if (completas == total && total > 0) LanzarConfeti();
        // Deja el Excel bonito al día (si está abierto en Excel no pasa nada: se actualiza la próxima vez)
        try { ExcelResultados.Generar(RegistroResultados.Ruta); } catch { }
    }

    void Comenzar()
    {
        participante = string.IsNullOrEmpty(nombreEscrito.Trim()) ? "Sin nombre" : nombreEscrito.Trim();
        PlayerPrefs.SetString("ultimo_participante", participante);
        RegistroResultados.participante = participante;
        ReiniciarTodas();
        Debug.Log("Participante: " + participante);
        if (elegirEntornoAlEmpezar) AbrirEntorno(false);
        else DespuesDeEntorno();
    }

    void DespuesDeEntorno()
    {
        if (HayLectoresActivos()) AbrirCalibracion();
        else AbrirAyudaOJugar();
    }

    // Elegir entorno 
    void AbrirEntorno(bool desdePausa)
    {
        entornoDesdePausa = desdePausa;
        pantalla = Pantalla.Entorno;
        Bloquear(true);
    }

    void ElegirEntorno(EntornoSimulador.Entorno e)
    {
        if (EntornoSimulador.Instancia != null) EntornoSimulador.Instancia.Elegir(e);
        // Solo se reinician las tareas del entorno nuevo: lo que hiciste en el otro se queda en los resultados
        foreach (TareaBase t in tareas) if (EnEntorno(t) || t is TareaCirugia) { if (t.gameObject.activeInHierarchy) t.Reiniciar(); }
        tTodasCompletas = -1f;
        for (int i = 0; i < tareas.Length; i++) if (tareas[i] != null) zonas[i] = TareaBase.BoundsDe(tareas[i].transform);
        if (entornoDesdePausa) Continuar();
        else DespuesDeEntorno();
    }

    bool HayLectoresActivos()
    {
        if (lectores == null) return false;
        foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled) return true;
        return false;
    }

    void AbrirAyudaOJugar()
    {
        if (mostrarAyudaAlEmpezar) { pantalla = Pantalla.Ayuda; Bloquear(true); }
        else { pantalla = Pantalla.Jugando; Bloquear(false); }
    }

    void AbrirCalibracion()
    {
        pantalla = Pantalla.Calibracion;
        Bloquear(true);
        IniciarCalibraciones();
    }

    // Calibra las pinzas conectadas que aún no se calibraron en esta sesión
    void IniciarCalibraciones()
    {
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled || !l.conectado || yaCalibrados.Contains(l)) continue;
            if (!l.Calibrando) l.Recalibrar();   // si ya se está calibrando, solo espera
            yaCalibrados.Add(l);
        }
    }

    void JugarDeNuevo()
    {
        ReiniciarTodas();
        pantalla = Pantalla.Jugando;
        Bloquear(false);
    }

    void NuevoJugador()
    {
        nombreEscrito = "";
        AbrirNombre();
    }

    // Letrero "¡TAREA TERMINADA!" 
    [Header("Letrero de tarea terminada")]
    public float segundosLetrero = 3f;
    readonly System.Collections.Generic.HashSet<TareaBase> yaAvisadas = new System.Collections.Generic.HashSet<TareaBase>();
    TareaBase tareaLetrero;
    float tLetrero = -100f;

    void RevisarTerminadas()
    {
        if (tareas == null) return;
        foreach (TareaBase t in tareas)
        {
            if (t == null || !t.mostrarEnPanel) continue;
            if (!t.completada) { yaAvisadas.Remove(t); continue; }
            if (yaAvisadas.Add(t)) { tareaLetrero = t; tLetrero = Time.unscaledTime; }
        }
    }

    void LetreroTerminada()
    {
        float pasado = Time.unscaledTime - tLetrero;
        if (tareaLetrero == null || pasado > segundosLetrero) return;
        // aparece y se desvanece
        float alfa = Mathf.Clamp01(pasado / 0.2f) * Mathf.Clamp01((segundosLetrero - pasado) / 0.5f);
        Color antes = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.45f * alfa);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, alfa);

        float w = Mathf.Min(560, Screen.width - 40), h = 210;
        Rect r = Ventana(w, h);
        GUIStyle titulo = Estilo(GUI.skin.label, 32, TextAnchor.MiddleCenter, FontStyle.Bold);
        titulo.normal.textColor = new Color(0.45f, 1f, 0.5f);
        GUIStyle sub = Estilo(GUI.skin.label, 20, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle dat = Estilo(GUI.skin.label, 16, TextAnchor.MiddleCenter);

        TareaBase t = tareaLetrero;
        GUI.Label(new Rect(r.x, r.y + 18, w, 44), "¡TAREA TERMINADA!", titulo);
        GUI.Label(new Rect(r.x, r.y + 70, w, 30), t.nombreTarea, sub);
        GUI.Label(new Rect(r.x, r.y + 112, w, 26),
                  "Tiempo: <b>" + FormatoTiempo(t.tiempo) + "</b>    Precisión: <b>" + t.PrecisionFinal.ToString("F0") + "%</b>    Errores: <b>" + t.errores + "</b>", dat);
        int faltan = 0;
        foreach (TareaBase o in tareas) if (o != null && o.mostrarEnPanel && o.gameObject.activeInHierarchy && !o.completada) faltan++;
        GUI.Label(new Rect(r.x, r.y + 148, w, 26),
                  "<color=#bbbbbb>" + (faltan > 0 ? "Te faltan " + faltan + (faltan == 1 ? " tarea" : " tareas") : "¡Completaste todas!") + "</color>", dat);
        GUI.color = antes;
    }

    void ReiniciarTodas()
    {
        yaAvisadas.Clear();
        tareaLetrero = null;
        foreach (TareaBase t in tareas) if (t != null) t.Reiniciar();
        tTodasCompletas = -1f;
    }

    TareaBase Activa()
    {
        TareaBase mejor = null;
        foreach (TareaBase t in tareas)
            if (t != null && t.iniciada && t.gameObject.activeInHierarchy && (mejor == null || t.ultimaActividad > mejor.ultimaActividad)) mejor = t;
        return mejor;
    }

    bool TodasCompletas()
    {
        int n = 0;
        foreach (TareaBase t in tareas)
        {
            if (!EnEntorno(t)) continue;
            if (!t.completada) return false;
            n++;
        }
        return n > 0;
    }

  
    void Update()
    {
        // ¿Teclado o pinza física? (se guarda en el CSV)
        bool fisica = false;
        foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled && l.conectado) fisica = true;
        RegistroResultados.control = fisica ? "Pinza fisica" : "Teclado";

        // En la pregunta de "¿terminar sesión?", Esc = no terminar
        if (pantalla == Pantalla.Terminar)
        {
            if (Input.GetKeyDown(teclaSalir)) NoTerminar();
            return;
        }

        if (Input.GetKeyDown(teclaSalir))
        {
            if (pantalla == Pantalla.Salir) Cancelar();
            else PreguntarSalir();
            return;
        }

        MedirRecorrido();
        RevisarTerminadas();

        if (pantalla == Pantalla.Calibracion)
        {
            IniciarCalibraciones();   // por si el Arduino se conectó después
            // Con una o con DOS pinzas: C centra las conectadas; cada pinza guarda con SUS teclas
            // (izquierda 1 = cerrada, 2 = abierta;  derecha 9 = cerrada, 0 = abierta)
            foreach (LectorPinza l in lectores)
            {
                if (l == null || !l.isActiveAndEnabled || !l.conectado) continue;
                if (Input.GetKeyDown(l.teclaCentrar)) l.Centrar();
                if (Input.GetKeyDown(l.teclaCerrada)) l.GuardarCerrada();
                if (Input.GetKeyDown(l.teclaAbierta)) l.GuardarAbierta();
            }
            if (Input.GetKeyDown(KeyCode.Return) && CalibracionLista()) AbrirAyudaOJugar();
            return;
        }

        if (pantalla == Pantalla.Pausa)
        {
            if (Input.GetKeyDown(teclaPausa)) Continuar();
            return;
        }

        if (pantalla != Pantalla.Jugando) return;

        if (Input.GetKeyDown(teclaPausa)) { Pausar(); return; }
        if (Input.GetKeyDown(teclaAyuda)) { pantalla = Pantalla.Ayuda; Bloquear(true); return; }

        // Cuando terminas todas, espera un momento y muestra la pantalla final
        if (TodasCompletas())
        {
            if (tTodasCompletas < 0f) tTodasCompletas = Time.unscaledTime;
            else if (Time.unscaledTime - tTodasCompletas > esperaPantallaFinal) { AbrirFinal(); return; }
        }
        else tTodasCompletas = -1f;

        if (Input.GetKeyDown(teclaNuevoJugador)) { NuevoJugador(); return; }
        if (Input.GetKeyDown(teclaTerminar)) { PreguntarTerminar(); return; }
        if (Input.GetKeyDown(teclaReiniciar)) { TareaBase a = Activa(); if (a != null) a.Reiniciar(); }
        if (Input.GetKeyDown(teclaReiniciarTodo)) ReiniciarTodas();
    }

    // Suma lo que se movió la punta de cada pinza a la tarea que se está haciendo
    void MedirRecorrido()
    {
        if (puntas == null) return;
        TareaBase a = pantalla == Pantalla.Jugando ? Activa() : null;
        bool contar = a != null && a.iniciada && !a.completada;
        for (int i = 0; i < puntas.Length; i++)
        {
            if (puntas[i] == null) continue;
            Vector3 p = puntas[i].position;
            float d = Vector3.Distance(p, ultimaPos[i]);
            ultimaPos[i] = p;
            if (!contar || d < 0.0005f || d > 1f) continue;   // ignora temblorcitos y saltos (reinicios)
            float cm = d * cmPorUnidad;
            if (i == 0) a.recorridoIzq += cm; else a.recorridoDer += cm;
        }
    }

    bool DosPinzas { get { return puntas != null && puntas.Length > 1; } }

    string TextoRecorrido(TareaBase t)
    {
        if (DosPinzas) return "Izq " + t.recorridoIzq.ToString("F0") + " cm  |  Der " + t.recorridoDer.ToString("F0") + " cm";
        return t.recorridoIzq.ToString("F0") + " cm";
    }

    // Tarea no iniciada más cercana a alguna pinza (para mostrar su instrucción)
    TareaBase TareaCercana()
    {
        if (puntas == null || zonas == null) return null;
        TareaBase mejor = null;
        float mejorD = distanciaInstruccion * distanciaInstruccion;
        for (int i = 0; i < tareas.Length; i++)
        {
            TareaBase t = tareas[i];
            if (!EnEntorno(t) || t.iniciada) continue;
            foreach (Transform p in puntas)
            {
                if (p == null) continue;
                float d = zonas[i].SqrDistance(p.position);
                if (d <= mejorD) { mejorD = d; mejor = t; }
            }
        }
        return mejor;
    }

    // ======================================================================
    //  DIBUJO
    // ======================================================================
    void OnGUI()
    {
        if (tareas == null) return;

        switch (pantalla)
        {
            case Pantalla.Nombre: PantallaNombre(); break;
            case Pantalla.Final: PantallaFinal(); break;
            case Pantalla.Resultados: PantallaResultados(); break;
            case Pantalla.Salir: PantallaSalir(); break;
            case Pantalla.Ayuda: PantallaAyuda(); break;
            case Pantalla.Calibracion: PantallaCalibracion(); break;
            case Pantalla.Pausa: PantallaPausa(); break;
            case Pantalla.Entorno: PantallaEntorno(); break;
            case Pantalla.Terminar: PantallaTerminar(); break;
            default: Marcadores(); BotonPausa(); LetreroTerminada(); break;
        }
        DibujarConfeti();
    }

    // ---------- CONFETI al terminar todas las tareas del entorno ----------
    struct Papelito { public Vector2 pos, vel; public float giro, velGiro, ancho, alto, fase; public Color color; }
    readonly System.Collections.Generic.List<Papelito> confeti = new System.Collections.Generic.List<Papelito>();
    float tConfeti = -100f, tUltimoConfeti;
    static readonly Color[] coloresConfeti = {
        new Color(1f, 0.35f, 0.55f), new Color(1f, 0.8f, 0.2f), new Color(0.3f, 0.85f, 1f),
        new Color(0.45f, 1f, 0.5f), new Color(0.75f, 0.5f, 1f), new Color(1f, 0.55f, 0.25f), Color.white };

    void LanzarConfeti()
    {
        confeti.Clear();
        tConfeti = Time.unscaledTime; tUltimoConfeti = tConfeti;
        float w = Screen.width, h = Screen.height;
        // Lluvia desde arriba (cae sobre la pantalla de felicidades)
        for (int i = 0; i < 220; i++)
        {
            Papelito p = new Papelito();
            p.pos = new Vector2(Random.Range(0f, w), -Random.Range(10f, h * 0.9f));
            p.vel = new Vector2(Random.Range(-60f, 60f), Random.Range(40f, 180f));
            p.giro = Random.Range(0f, 360f); p.velGiro = Random.Range(-540f, 540f);
            p.ancho = Random.Range(7f, 13f); p.alto = Random.Range(4f, 8f);
            p.fase = Random.Range(0f, 6.28f);
            p.color = coloresConfeti[Random.Range(0, coloresConfeti.Length)];
            confeti.Add(p);
        }
        // Dos cañones en las esquinas de abajo
        for (int i = 0; i < 380; i++)
        {
            bool izq = i % 2 == 0;   // dos cañones: esquinas de abajo, disparando hacia arriba y al centro
            Papelito p = new Papelito();
            p.pos = new Vector2(izq ? -10f : w + 10f, h * Random.Range(0.75f, 1.0f));
            float ang = Random.Range(50f, 80f) * Mathf.Deg2Rad;
            float vel = Random.Range(0.75f, 1.35f) * h;
            p.vel = new Vector2((izq ? 1f : -1f) * Mathf.Cos(ang) * vel, -Mathf.Sin(ang) * vel);
            p.giro = Random.Range(0f, 360f); p.velGiro = Random.Range(-540f, 540f);
            p.ancho = Random.Range(7f, 13f); p.alto = Random.Range(4f, 8f);
            p.fase = Random.Range(0f, 6.28f);
            p.color = coloresConfeti[Random.Range(0, coloresConfeti.Length)];
            confeti.Add(p);
        }
    }

    void DibujarConfeti()
    {
        if (confeti.Count == 0) return;
        float ahora = Time.unscaledTime;
        if (Event.current.type == EventType.Repaint)
        {
            float dt = Mathf.Min(ahora - tUltimoConfeti, 0.05f);
            tUltimoConfeti = ahora;
            float g = Screen.height * 1.1f;
            for (int i = confeti.Count - 1; i >= 0; i--)
            {
                Papelito p = confeti[i];
                p.vel.y += g * dt;
                p.vel *= 1f - 1.6f * dt;                                   // aire: frena y cae lento
                p.pos += p.vel * dt + new Vector2(Mathf.Sin(ahora * 3f + p.fase) * 25f * dt, 0f);   // se mece
                p.giro += p.velGiro * dt;
                confeti[i] = p;
                if (p.pos.y > Screen.height + 30f) confeti.RemoveAt(i);
            }
        }
        float alfa = Mathf.Clamp01((9f - (ahora - tConfeti)) / 1.5f);     // dura ~9 s y se desvanece
        if (alfa <= 0f) { confeti.Clear(); return; }
        Matrix4x4 m = GUI.matrix; Color c0 = GUI.color;
        foreach (Papelito p in confeti)
        {
            float voltear = Mathf.Abs(Mathf.Cos(ahora * 6f + p.fase));     // efecto de papelito girando
            GUI.color = new Color(p.color.r, p.color.g, p.color.b, alfa);
            GUIUtility.RotateAroundPivot(p.giro, p.pos);
            GUI.DrawTexture(new Rect(p.pos.x - p.ancho / 2f, p.pos.y - p.alto * voltear / 2f, p.ancho, Mathf.Max(1.5f, p.alto * voltear)), Texture2D.whiteTexture);
            GUI.matrix = m;
        }
        GUI.color = c0;
    }

    // Estilos
    GUIStyle Estilo(GUIStyle baseS, int tam, TextAnchor al, FontStyle fs = FontStyle.Normal)
    {
        GUIStyle s = new GUIStyle(baseS) { fontSize = tam, alignment = al, fontStyle = fs, richText = true, wordWrap = false };
        s.normal.textColor = Color.white;
        return s;
    }

    void Oscurecer()
    {
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    Rect Ventana(float w, float h)
    {
        Rect r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(r, "");
        GUI.Box(r, "");   // doble para que sea más opaco
        return r;
    }

    // Marcadores mientras juegas
    void Marcadores()
    {
        GUIStyle s = Estilo(GUI.skin.box, tamanoLetra, TextAnchor.UpperLeft);
        s.padding = new RectOffset(10, 10, 6, 6);

        TareaBase a = Activa();
        bool mostrandoActiva = a != null && a.mostrarEnPanel &&
                               (!a.completada || Time.time - a.ultimaActividad < segundosMensajeFinal);
        if (mostrandoActiva)
        {
            // Compacto: nombre + qué hacer (1 línea) + datos en 2 líneas, letra más chica
            int chico = Mathf.Max(11, tamanoLetra - 3);
            GUIStyle sc = Estilo(GUI.skin.box, chico, TextAnchor.UpperLeft);
            sc.padding = new RectOffset(8, 8, 4, 4);
            sc.normal.background = Fondo();
            string queHacer = a is PasoCirugia ? ((PasoCirugia)a).ayuda : PrimeraLinea(a.instrucciones);
            string txt = "<b>" + a.nombreTarea.ToUpper() + "</b>   <color=#9fd8ff>" + a.detalleAvance + "</color>\n" +
                         "<color=#cccccc>" + queHacer + "</color>\n" +
                         "<color=#66ff66>Aciertos " + a.aciertos + "</color>  ·  <color=#ff7766>Errores " + a.errores + "</color>  ·  Precisión " + (a.aciertos + a.errores > 0 ? a.Precision.ToString("F0") + "%" : "--") + "  ·  " + a.tiempo.ToString("F1") + " s  ·  " + TextoRecorrido(a);
            if (a.completada) txt += "\n<color=#66ff66><b>¡COMPLETADA!</b></color>";
            Caja(10, false, txt, sc);
        }
        else
        {
            TareaBase cerca = TareaCercana();
            if (cerca != null)
                Caja(10, false, "<b><color=#66e0ff>TAREA: " + cerca.nombreTarea.ToUpper() + "</color></b>\n" +
                                cerca.instrucciones + "\n" +
                                "<size=" + (tamanoLetra - 3) + "><color=#bbbbbb>(" + teclaAyuda + " = ayuda)</color></size>", s);
            else
                Caja(10, false, "Participante: <b>" + participante + "</b>\n" +
                                "Acerca una pinza a una tarea para ver qué hacer\n" +
                                "(" + teclaAyuda + " = ayuda,  " + teclaNuevoJugador + " = nuevo jugador,  " +
                                teclaTerminar + " = terminar,  Esc = salir)", s);
        }

        string res = "<b>RESULTADOS - " + participante + "</b>";
        int n = 0;
        foreach (TareaBase t in tareas)
        {
            if (!Visible(t) || !t.completada) continue;
            res += "\n<color=#66ff66>•</color> " + t.nombreTarea + ": " + t.tiempo.ToString("F1") + " s | " +
                   t.Precision.ToString("F0") + "% | " + t.aciertos + " aciertos | " + t.errores + " errores";
            n++;
        }
        if (n > 0) Caja(10, true, res, s);
    }

    static string PrimeraLinea(string t)
    {
        if (string.IsNullOrEmpty(t)) return "";
        int i = t.IndexOf('\n');
        return i < 0 ? t : t.Substring(0, i);
    }

    // Fondo semitransparente (deja ver la escena detrás del cuadro)
    static Texture2D fondo;
    static Texture2D Fondo()
    {
        if (fondo == null)
        {
            fondo = new Texture2D(1, 1);
            fondo.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.45f));
            fondo.Apply();
        }
        return fondo;
    }

    void Caja(float y, bool derecha, string texto, GUIStyle s)
    {
        GUIContent c = new GUIContent(texto);
        Vector2 tam = s.CalcSize(c);
        float w = tam.x + 4f, h = tam.y + 2f;
        float x = derecha ? Screen.width - w - 10f : 10f;
        GUI.Box(new Rect(x, y, w, h), c, s);
    }

    // Pantalla: nombre 
    void PantallaNombre()
    {
        Oscurecer();
        float w = 520, h = 250;
        Rect r = Ventana(w, h);

        GUIStyle titulo = Estilo(GUI.skin.label, 22, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle txt = Estilo(GUI.skin.label, 16, TextAnchor.MiddleLeft);
        GUIStyle txtEstado = Estilo(GUI.skin.label, 14, TextAnchor.UpperLeft);
        txtEstado.wordWrap = true;
        GUIStyle campo = new GUIStyle(GUI.skin.textField) { fontSize = 18 };
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 18 };

        GUI.Label(new Rect(r.x, r.y + 15, w, 30), "SIMULADOR LAPAROSCÓPICO", titulo);
        GUI.Label(new Rect(r.x + 25, r.y + 60, w - 50, 25), "Nombre del participante:", txt);

        Event e = Event.current;
        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
        {
            Comenzar();
            e.Use();
            return;
        }

        GUI.SetNextControlName("campoNombre");
        nombreEscrito = GUI.TextField(new Rect(r.x + 25, r.y + 90, w - 50, 34), nombreEscrito, 40, campo);
        if (enfocar) { GUI.FocusControl("campoNombre"); enfocar = false; }

        GUI.Label(new Rect(r.x + 25, r.y + 130, w - 50, 60), EstadoCorto(), txtEstado);
        if (GUI.Button(new Rect(r.x + w / 2f - 190, r.y + h - 60, 180, 40), "Comenzar", boton)) Comenzar();
        if (GUI.Button(new Rect(r.x + w / 2f + 10, r.y + h - 60, 180, 40), "Salir", boton)) PreguntarSalir();
    }

    // Pantalla: ayuda
    static string Tecla(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.LeftArrow: return "←";
            case KeyCode.RightArrow: return "→";
            case KeyCode.UpArrow: return "↑";
            case KeyCode.DownArrow: return "↓";
            case KeyCode.Space: return "Espacio";
            case KeyCode.Comma: return ",";
            case KeyCode.Period: return ".";
            case KeyCode.Alpha1: return "1";
            case KeyCode.Alpha2: return "2";
            case KeyCode.RightShift: return "Shift der.";
            case KeyCode.RightControl: return "Ctrl der.";
            case KeyCode.Return: return "Enter";
            default: return k.ToString();
        }
    }

    string TeclasDe(int i)
    {
        ControlTrocar c = trocares[i];
        PinzaAgarre pz = c.pinza != null ? c.pinza.GetComponent<PinzaAgarre>() : null;
        return "Lados " + Tecla(c.teclaIzquierda) + " / " + Tecla(c.teclaDerecha) +
               "    Subir-bajar " + Tecla(c.teclaArriba) + " / " + Tecla(c.teclaAbajo) +
               "    Meter-sacar " + Tecla(c.teclaMeter) + " / " + Tecla(c.teclaSacar) +
               "    Girar " + Tecla(c.teclaGiroA) + " / " + Tecla(c.teclaGiroB) +
               (pz != null ? "    Cerrar " + Tecla(pz.teclaCerrar) : "");
    }

    // LectorPinza activo de esta pinza (si tiene)
    LectorPinza LectorDe(int i)
    {
        ControlTrocar c = trocares[i];
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled) continue;
            if (l.trocar == c || (l.pinza != null && c.pinza != null && l.pinza.transform == c.pinza)) return l;
        }
        return null;
    }

    string AyudaPinza(int i)
    {
        LectorPinza l = LectorDe(i);
        ControlTrocar c = trocares[i];

        if (l != null && l.conectado)
        {
            return "<color=#66ff66>Pinza física conectada</color>\n" +
                   "   • <b>Mover la punta:</b> inclina la pinza real hacia arriba, abajo y a los lados (gira sobre el trocar)\n" +
                   "   • <b>Girar la pinza:</b> gira el mango sobre su propio eje\n" +
                   "   • <b>Abrir / cerrar:</b> aprieta y suelta el mango\n" +
                   "   • <b>Meter / sacar:</b> teclas " + Tecla(c.teclaMeter) + " / " + Tecla(c.teclaSacar) + "\n" +
                   "   • <b>Centrar:</b> pon la pinza en su posición normal y presiona " + Tecla(l.teclaCentrar) +
                   "     <b>Recalibrar sensores:</b> " + Tecla(l.teclaRecalibrar) + " (con la pinza quieta)";
        }

        string buscando = "";
        if (l != null && !l.conectado && (l.estado.StartsWith("Buscando") || l.estado.StartsWith("Probando")))
            buscando = "  <color=#ffcc66>(buscando pinza física...)</color>";

        return "Teclado" + buscando + ":  " + TeclasDe(i);
    }

    string EstadoCorto()
    {
        if (!HayLectoresActivos()) return "Control: Teclado";
        bool buscando = false, alguna = false;
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled) continue;
            if (l.conectado) alguna = true;
            else if (l.estado.StartsWith("Buscando") || l.estado.StartsWith("Probando")) buscando = true;
        }
        if (alguna) return "<color=#66ff66>Pinza física detectada.</color> Después del nombre se calibra.";
        if (buscando) return "<color=#ffcc66>Buscando pinza física...</color>";
        // Dice POR QUÉ no está conectada (para saber qué revisar)
        string porque = "";
        foreach (LectorPinza l in lectores)
            if (l != null && l.isActiveAndEnabled && !string.IsNullOrEmpty(l.estado)) { porque = l.estado; break; }
        return "Pinza física no conectada: se usará el teclado.\n<size=12><color=#ffcc66>" + porque + "</color></size>";
    }

    LectorPinza UnicoConectado()
    {
        LectorPinza u = null;
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled || !l.conectado) continue;
            if (u != null) return null;   // hay más de una: solo botones
            u = l;
        }
        return u;
    }

    bool AlgunaBuscando()
    {
        foreach (LectorPinza l in lectores)
            if (l != null && l.isActiveAndEnabled && !l.conectado &&
                (l.estado.StartsWith("Buscando") || l.estado.StartsWith("Probando"))) return true;
        return false;
    }

    // Lista para continuar: todas las conectadas calibradas y centradas (y nadie buscando)
    bool CalibracionLista()
    {
        if (AlgunaBuscando()) return false;
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled || !l.conectado) continue;
            if (l.Calibrando || l.FaltaCentrar || !l.AperturaCalibrada) return false;
        }
        return true;
    }

    void PantallaCalibracion()
    {
        Oscurecer();
        int n = 0;
        foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled) n++;
        float w = Mathf.Min(760, Screen.width - 40), h = Mathf.Min(150 + n * 250, Screen.height - 40);
        Rect r = Ventana(w, h);

        GUIStyle titulo = Estilo(GUI.skin.label, 22, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sec = Estilo(GUI.skin.label, 17, TextAnchor.UpperLeft, FontStyle.Bold);
        GUIStyle txt = Estilo(GUI.skin.label, 15, TextAnchor.UpperLeft);
        txt.wordWrap = true;
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 15 };
        GUIStyle botonG = new GUIStyle(GUI.skin.button) { fontSize = 18 };

        GUI.Label(new Rect(r.x, r.y + 12, w, 30), "CALIBRACIÓN DE LA PINZA FÍSICA", titulo);

        float y = r.y + 55;
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled) continue;
            float x = r.x + 25, ancho = w - 50;
            if (n > 1) { GUI.Label(new Rect(x, y, ancho, 24), "Pinza " + l.nombre, sec); y += 28; }

            // Paso 1: conexión
            string paso1;
            if (l.conectado) paso1 = "<color=#66ff66>1. Conectada</color> (" + l.puertoUsado + ")";
            else if (l.estado.StartsWith("Buscando") || l.estado.StartsWith("Probando"))
                paso1 = "<color=#ffcc66>1. Buscando el Arduino...</color>  (" + l.estado + ")";
            else paso1 = "<color=#ff8080>1. No se encontró la pinza física.</color> Revisa el cable USB. Se usará el teclado.";
            GUI.Label(new Rect(x, y, ancho, 24), paso1, txt); y += 28;
            if (!l.conectado) { y += 10; continue; }

            // Paso 2: sensores
            string paso2 = l.Calibrando
                ? "<color=#ffff66><b>2. Calibrando sensores... deja la pinza QUIETA sobre la mesa</b></color>"
                : "<color=#66ff66>2. Sensores calibrados</color>";
            GUI.Label(new Rect(x, y, ancho, 24), paso2, txt); y += 28;

            // Paso 3: posición inicial
            if (!l.Calibrando)
            {
                if (l.FaltaCentrar)
                {
                    GUI.Label(new Rect(x, y, ancho - 170, 44),
                        "<color=#ffff66><b>3. Pon la pinza en su posición normal (como entra a la caja)</b></color>\n    y presiona " +
                        l.teclaCentrar + " o el botón", txt);
                    if (GUI.Button(new Rect(x + ancho - 160, y + 2, 160, 36), "Centrar", boton)) l.Centrar();
                    y += 48;
                }
                else
                {
                    GUI.Label(new Rect(x, y, ancho, 24), "<color=#66ff66>3. Posición inicial lista</color>", txt);
                    y += 28;
                }

                // Paso 4: apertura (obligatorio en cada juego)
                string est = l.AperturaCalibrada
                    ? "<color=#66ff66>4. Abrir / cerrar listo</color>  (usa el eje " + l.ejeApertura + ")"
                    : "<color=#ffff66><b>4. Abrir / cerrar:</b></color> aprieta el gatillo y guarda CERRADA; luego ábrelo completo y guarda ABIERTA";
                GUI.Label(new Rect(x, y, ancho, 24), est, txt); y += 26;
                GUI.Label(new Rect(x + 20, y, ancho - 20, 24),
                    (l.GuardoCerrada ? "<color=#66ff66>✔ Cerrada</color>" : "○ Cerrada") + "     " +
                    (l.GuardoAbierta ? "<color=#66ff66>✔ Abierta</color>" : "○ Abierta"), txt);
                y += 28;
                float bw = (ancho - 40) / 2f;
                if (GUI.Button(new Rect(x + 20, y, bw, 34), "Guardar CERRADA  (tecla " + Tecla(l.teclaCerrada) + ")", boton)) l.GuardarCerrada();
                if (GUI.Button(new Rect(x + 30 + bw, y, bw, 34), "Guardar ABIERTA  (tecla " + Tecla(l.teclaAbierta) + ")", boton)) l.GuardarAbierta();
                y += 44;
            }
            y += 10;
        }

        // Botones
        bool lista = CalibracionLista();
        bool ninguna = UnicoConectado() == null && !HayConectada();
        float bw2 = 220, bh = 44, by = r.y + h - bh - 18;
        if (HayConectada() && GUI.Button(new Rect(r.x + w / 2f - bw2 - 10, by, bw2, bh), "Repetir calibración", botonG))
        {
            foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled && l.conectado) { l.Recalibrar(); l.OlvidarApertura(); }
        }
        GUI.enabled = lista;
        string txtCont = ninguna && !AlgunaBuscando() ? "Continuar con teclado" : lista ? "Continuar" : "Espera...";
        float cx = HayConectada() ? r.x + w / 2f + 10 : r.x + (w - bw2) / 2f;
        if (GUI.Button(new Rect(cx, by, bw2, bh), txtCont, botonG)) AbrirAyudaOJugar();
        GUI.enabled = true;
    }

    bool HayConectada()
    {
        foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled && l.conectado) return true;
        return false;
    }

    // Estado de las pinzas físicas para mostrarlo en los menús (vacío si no hay sensores activos)
    string EstadoPinzas()
    {
        if (lectores == null) return "";
        string r = "";
        int activos = 0;
        foreach (LectorPinza l in lectores) if (l != null && l.isActiveAndEnabled) activos++;
        foreach (LectorPinza l in lectores)
        {
            if (l == null || !l.isActiveAndEnabled) continue;
            string quien = activos > 1 ? "Pinza física " + l.nombre + ": " : "Pinza física: ";
            string linea;
            if (!l.conectado)
            {
                if (l.estado.StartsWith("Buscando") || l.estado.StartsWith("Probando"))
                    linea = "<color=#ffcc66>buscando el Arduino...</color>";
                else
                    linea = "<color=#bbbbbb>no conectada (se usa el teclado)</color>";
            }
            else if (l.Calibrando)
                linea = "<color=#ffff66><b>Calibrando... deja la pinza QUIETA sobre la mesa</b></color>";
            else if (l.FaltaCentrar)
                linea = "<color=#66ff66>lista.</color> Al empezar: pon la pinza en su posición normal y presiona <b>" + l.teclaCentrar + "</b>";
            else
                linea = "<color=#66ff66>lista</color>";
            r += (r.Length > 0 ? "\n" : "") + quien + linea;
        }
        return r;
    }

    void PantallaAyuda()
    {
        Oscurecer();
        float w = Mathf.Min(920, Screen.width - 40), h = Mathf.Min(660, Screen.height - 40);
        Rect r = Ventana(w, h);

        GUIStyle titulo = Estilo(GUI.skin.label, 24, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sec = Estilo(GUI.skin.label, 17, TextAnchor.UpperLeft, FontStyle.Bold);
        GUIStyle txt = Estilo(GUI.skin.label, 14, TextAnchor.UpperLeft);
        txt.wordWrap = true;
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 18 };

        GUILayout.BeginArea(new Rect(r.x + 25, r.y + 15, w - 50, h - 85));
        scrollAyuda = GUILayout.BeginScrollView(scrollAyuda);
        GUILayout.Label("CÓMO USAR EL SIMULADOR", titulo);
        GUILayout.Space(8);
        string estadoPinzas = EstadoPinzas();
        if (!string.IsNullOrEmpty(estadoPinzas))
        {
            GUILayout.Label(estadoPinzas, txt);
            GUILayout.Space(6);
        }

        GUILayout.Label("<color=#66e0ff>Controles de las pinzas</color>", sec);
        if (trocares != null)
        {
            for (int i = 0; i < trocares.Length; i++)
            {
                string lado = trocares.Length > 1 ? (i == 0 ? "<b>Pinza izquierda</b> - " : "<b>Pinza derecha</b> - ") : "";
                GUILayout.Label(lado + AyudaPinza(i), txt);
                GUILayout.Space(4);
            }
        }
        GUILayout.Space(8);

        GUILayout.Label("<color=#66e0ff>Tareas</color>", sec);
        foreach (TareaBase t in tareas)
        {
            if (!EnEntorno(t)) continue;
            string desc = t is PasoCirugia ? ((PasoCirugia)t).ayuda : t.instrucciones.Replace("\n", " ");
            GUILayout.Label("<b>• " + t.nombreTarea + ":</b>  " + desc, txt);
        }
        GUILayout.Space(10);

        GUILayout.Label("<color=#66e0ff>Se mide</color>", sec);
        GUILayout.Label("Tiempo, aciertos, errores, precisión y la distancia que recorren las pinzas " +
                        "(menos distancia = movimientos más eficientes).", txt);
        GUILayout.Space(6);
        GUILayout.Label("<color=#bbbbbb>" + teclaPausa + " = pausa   C / M = cambiar instrumento   " + teclaAyuda + " = ver esta ayuda   " + teclaReiniciar + " = reiniciar tarea   " +
                        teclaTerminar + " = terminar sesión   Esc = salir</color>", txt);
        GUILayout.EndScrollView();
        GUILayout.EndArea();

        if (GUI.Button(new Rect(r.x + (w - 200) / 2f, r.y + h - 60, 200, 44), "¡Empezar!", boton))
        {
            pantalla = Pantalla.Jugando;
            Bloquear(false);
        }
    }

    // ---------- Botón de pausa (arriba al centro, mientras juegas) ----------
    void BotonPausa()
    {
        GUIStyle b = new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
        float w = 150, h = 34;
        if (GUI.Button(new Rect((Screen.width - w) / 2f, 10, w, h), "II  Pausa (" + teclaPausa + ")", b)) Pausar();
    }

    // ---------- Pantalla: PAUSA ----------
    void PantallaPausa()
    {
        Oscurecer();
        var herr = new System.Collections.Generic.List<HerramientaPinza>(HerramientaPinza.Todas);
        herr.Sort((a2, b2) => a2.transform.position.x.CompareTo(b2.transform.position.x));
        float w = Mathf.Min(620, Screen.width - 30), h = 400 + herr.Count * 46;
        Rect r = Ventana(w, h);
        GUIStyle titulo = Estilo(GUI.skin.label, 30, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sub = Estilo(GUI.skin.label, 15, TextAnchor.MiddleCenter);
        GUIStyle izq = Estilo(GUI.skin.label, 15, TextAnchor.MiddleLeft, FontStyle.Bold);
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 17 };
        GUIStyle chico = new GUIStyle(GUI.skin.button) { fontSize = 14 };

        GUI.Label(new Rect(r.x, r.y + 14, w, 40), "PAUSA", titulo);
        TareaBase a = Activa();
        string info = "Participante: <b>" + participante + "</b>   ·   Entorno: <b>" + EntornoSimulador.Nombres[(int)EntornoSimulador.Actual] + "</b>";
        if (a != null && !a.completada)
            info += "\nTarea: <b>" + a.nombreTarea + "</b>   ·   Tiempo: " + a.tiempo.ToString("F1") + " s   ·   Avance: " +
                    Mathf.FloorToInt(a.avance * 100f + 0.001f) + "%";
        GUI.Label(new Rect(r.x, r.y + 58, w, 44), info, sub);
        GUI.Label(new Rect(r.x, r.y + 102, w, 22), "<color=#bbbbbb>El tiempo está detenido y las pinzas no mueven nada.</color>", sub);

        float bw = (w - 60 - 14) / 2f, bh = 40, gap = 14;
        float x0 = r.x + 30, y = r.y + 134;

        // Instrumento de cada pinza
        foreach (HerramientaPinza hp in herr)
        {
            GUI.Label(new Rect(x0, y, 60, 36), hp.Lado + ":", izq);
            float cw = (w - 60 - 70) / (float)HerramientaPinza.Disponibles;
            for (int k = 0; k < HerramientaPinza.Disponibles; k++)
            {
                bool sel = (int)hp.tipo == k;
                string t = (sel ? "> " : "") + HerramientaPinza.Nombres[k].Replace("Pinza de agarre", "Agarre");
                if (GUI.Button(new Rect(x0 + 62 + k * cw, y, cw - 6, 36), t, chico)) hp.Cambiar((HerramientaPinza.Tipo)k);
            }
            y += 46;
        }
        y += 4;

        if (GUI.Button(new Rect(x0, y, bw * 2 + gap, bh), "Continuar  (" + teclaPausa + ")", boton)) Continuar();
        y += bh + gap;
        if (GUI.Button(new Rect(x0, y, bw, bh), "Reiniciar tarea", boton))
        {
            TareaBase t = Activa(); if (t != null) t.Reiniciar();
            Continuar();
        }
        if (GUI.Button(new Rect(x0 + bw + gap, y, bw, bh), "Reiniciar todo", boton)) { ReiniciarTodas(); Continuar(); }
        y += bh + gap;
        if (GUI.Button(new Rect(x0, y, bw * 2 + gap, bh), "Cambiar entorno", boton)) AbrirEntorno(true);
        y += bh + gap;
        if (GUI.Button(new Rect(x0, y, bw, bh), "Terminar sesión", boton)) PreguntarTerminar();
        if (GUI.Button(new Rect(x0 + bw + gap, y, bw, bh), "Salir", boton)) PreguntarSalir();
    }

    // Pantalla: elegir ENTORNO 
    void PantallaEntorno()
    {
        Oscurecer();
        float w = Mathf.Min(820, Screen.width - 30), h = 400;
        Rect r = Ventana(w, h);
        GUIStyle titulo = Estilo(GUI.skin.label, 26, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sub = Estilo(GUI.skin.label, 15, TextAnchor.MiddleCenter);
        GUIStyle tarjeta = new GUIStyle(GUI.skin.button) { fontSize = 15, alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
        tarjeta.padding = new RectOffset(16, 16, 14, 14);
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 16 };

        GUI.Label(new Rect(r.x, r.y + 16, w, 36), "¿EN QUÉ ENTORNO QUIERES ENTRENAR?", titulo);
        GUI.Label(new Rect(r.x, r.y + 54, w, 24), "Participante: <b>" + participante + "</b>", sub);

        float cw = (w - 60 - 20) / 2f, ch = 230, y = r.y + 92;
        string t1 = "<size=20><b>Tareas de entrenamiento</b></size>\n\n" +
                    "Ejercicios básicos de habilidad:\n" +
                    "• Cubos a la caja\n• Aros en postes\n• Tocar esferas en orden\n• Corte de tejido\n\n" +
                    "<color=#bbbbbb>Ideal para empezar.</color>";
        string t2 = "<size=20><b>Tareas de Cirugía</b></size>\n\n" +
                    "Hígado, vesícula, vasos y grasa.\n" +
                    "• Sellar con el cauterizador\n• Cortar con tijera\n• Controlar sangrados\n• Extraer la vesícula\n\n" +
                    "<color=#bbbbbb>Cambia de instrumento con C (izq.) / M (der.).</color>";
        if (GUI.Button(new Rect(r.x + 30, y, cw, ch), t1, tarjeta)) ElegirEntorno(EntornoSimulador.Entorno.Tareas);
        if (GUI.Button(new Rect(r.x + 30 + cw + 20, y, cw, ch), t2, tarjeta)) ElegirEntorno(EntornoSimulador.Entorno.Cirugia);

        if (entornoDesdePausa && GUI.Button(new Rect(r.x + (w - 180) / 2f, r.y + h - 56, 180, 40), "Volver", boton))
        {
            pantalla = Pantalla.Pausa;
            Bloquear(true);
        }
    }

    // Pantalla: ¿terminar la sesión? (para no terminarla por accidente con F) 
    void PreguntarTerminar()
    {
        if (pantalla == Pantalla.Terminar) return;
        pantallaAntesDeTerminar = pantalla;
        pantalla = Pantalla.Terminar;
        Bloquear(true);
    }

    void NoTerminar()
    {
        if (pantallaAntesDeTerminar == Pantalla.Pausa) { pantalla = Pantalla.Pausa; Bloquear(true); }
        else Continuar();
    }

    void PantallaTerminar()
    {
        Oscurecer();
        float w = 500, h = 220;
        Rect r = Ventana(w, h);
        GUIStyle titulo = Estilo(GUI.skin.label, 22, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sub = Estilo(GUI.skin.label, 15, TextAnchor.MiddleCenter);
        sub.wordWrap = true;
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 17 };

        int faltan = 0;
        foreach (TareaBase t in tareas) if (EnEntorno(t) && !t.completada) faltan++;
        GUI.Label(new Rect(r.x, r.y + 20, w, 32), "¿Seguro que quieres terminar la sesión?", titulo);
        GUI.Label(new Rect(r.x + 20, r.y + 60, w - 40, 50),
                  faltan > 0 ? "Te faltan " + faltan + (faltan == 1 ? " tarea" : " tareas") + ". Las que no termines quedarán como incompletas."
                             : "Se mostrarán tus resultados finales.", sub);

        float bw = 200, bh = 44;
        if (GUI.Button(new Rect(r.x + w / 2f - bw - 10, r.y + h - bh - 25, bw, bh), "Sí, terminar", boton)) AbrirFinal();
        if (GUI.Button(new Rect(r.x + w / 2f + 10, r.y + h - bh - 25, bw, bh), "No, continuar", boton)) NoTerminar();
    }

    //  Pantalla: ¿salir? 
    void PreguntarSalir()
    {
        if (pantalla != Pantalla.Salir) pantallaAntesDeSalir = pantalla;
        pantalla = Pantalla.Salir;
        Bloquear(true);
    }

    void Cancelar()
    {
        pantalla = pantallaAntesDeSalir;
        if (pantalla == Pantalla.Nombre) enfocar = true;
        Bloquear(pantalla != Pantalla.Jugando);
    }

    void PantallaSalir()
    {
        Oscurecer();
        float w = 440, h = 190;
        Rect r = Ventana(w, h);
        GUIStyle titulo = Estilo(GUI.skin.label, 22, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sub = Estilo(GUI.skin.label, 15, TextAnchor.MiddleCenter);
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 17 };

        GUI.Label(new Rect(r.x, r.y + 20, w, 32), "¿Salir del simulador?", titulo);
        GUI.Label(new Rect(r.x, r.y + 58, w, 24), "Los resultados terminados ya están guardados.", sub);

        float bw = 160, bh = 42;
        if (GUI.Button(new Rect(r.x + w / 2f - bw - 10, r.y + h - bh - 25, bw, bh), "Sí, salir", boton)) Salir();
        if (GUI.Button(new Rect(r.x + w / 2f + 10, r.y + h - bh - 25, bw, bh), "Cancelar", boton)) Cancelar();
    }

    void Salir()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;   // en Unity: detiene el Play
#else
        Application.Quit();                                 // en el programa (.exe): cierra
#endif
    }

    //  Pantalla: final 
    void PantallaFinal()
    {
        Oscurecer();
        int total, completas; float tiempoTotal, precProm; int errTotal;
        Resumen(out total, out completas, out tiempoTotal, out precProm, out errTotal);
        bool todas = completas == total && total > 0;

        float w = 720, h = todas ? 400 : 456;   // sin terminar: espacio para "Volver al juego"
        Rect r = Ventana(w, h);

        GUIStyle titulo = Estilo(GUI.skin.label, 26, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle sub = Estilo(GUI.skin.label, 17, TextAnchor.MiddleCenter);
        GUIStyle dato = Estilo(GUI.skin.label, 18, TextAnchor.MiddleCenter);
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 17 };

        string tituloTxt = todas ? "<color=#66ff66>¡FELICIDADES, " + participante.ToUpper() + "!</color>"
                                 : "SESIÓN TERMINADA - " + participante.ToUpper();
        GUI.Label(new Rect(r.x, r.y + 20, w, 36), tituloTxt, titulo);
        GUI.Label(new Rect(r.x, r.y + 60, w, 26),
                  todas ? "Completaste todas las tareas del entrenamiento"
                        : "Completaste " + completas + " de " + total + " tareas", sub);

        GUI.Label(new Rect(r.x, r.y + 110, w, 28), "Tiempo total:  <b>" + FormatoTiempo(tiempoTotal) + "</b>", dato);
        GUI.Label(new Rect(r.x, r.y + 142, w, 28), "Precisión promedio:  <b>" + precProm.ToString("F0") + "%</b>", dato);
        GUI.Label(new Rect(r.x, r.y + 174, w, 28), "Errores totales:  <b>" + errTotal + "</b>", dato);
        GUI.Label(new Rect(r.x, r.y + 206, w, 28), "Distancia recorrida:  <b>" + RecorridoSesion().ToString("F0") + " cm</b>", dato);

        float bw = 155, bh = 44, gap = 12, y = r.y + h - bh - 30;
        float x0 = r.x + (w - (bw * 4 + gap * 3)) / 2f;
        if (GUI.Button(new Rect(x0, y, bw, bh), "Ver resultados", boton)) { pantalla = Pantalla.Resultados; mensajeReporte = ""; }
        if (GUI.Button(new Rect(x0 + (bw + gap), y, bw, bh), "Jugar de nuevo", boton)) JugarDeNuevo();
        if (GUI.Button(new Rect(x0 + (bw + gap) * 2, y, bw, bh), "Nuevo jugador", boton)) NuevoJugador();
        if (GUI.Button(new Rect(x0 + (bw + gap) * 3, y, bw, bh), "Salir", boton)) PreguntarSalir();

        // Ir al otro entorno (mismo participante; los resultados que ya hiciste se conservan)
        bool enTareas = EntornoSimulador.Actual == EntornoSimulador.Entorno.Tareas;
        string otro = enTareas ? "Ir a Tareas de Cirugía  >" : "Ir a Tareas de entrenamiento  >";
        float ancho = bw * 4 + gap * 3;
        if (GUI.Button(new Rect(x0, y - bh - gap, ancho, bh), otro, boton))
        {
            entornoDesdePausa = true;   // al elegir, empieza a jugar directo (sin volver a pedir nombre)
            ElegirEntorno(enTareas ? EntornoSimulador.Entorno.Cirugia : EntornoSimulador.Entorno.Tareas);
        }

        // Si terminaste por error: regresa al juego tal como estaba (tareas, tiempos y avances se conservan)
        if (!todas)
        {
            GUIStyle botonV = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            botonV.normal.textColor = new Color(0.55f, 1f, 0.6f);
            if (GUI.Button(new Rect(x0, y - (bh + gap) * 2, ancho, bh), "<  Volver al juego (seguir donde ibas)", botonV)) Continuar();
        }
    }

    // Pantalla: resultados 
    void PantallaResultados()
    {
        Oscurecer();
        int filas = 0;
        foreach (TareaBase t in tareas) if (Visible(t)) filas++;

        float w = 840, h = 250 + filas * 32 + (string.IsNullOrEmpty(mensajeReporte) ? 0 : 30);
        Rect r = Ventana(w, h);

        GUIStyle titulo = Estilo(GUI.skin.label, 22, TextAnchor.MiddleCenter, FontStyle.Bold);
        GUIStyle info = Estilo(GUI.skin.label, 15, TextAnchor.MiddleCenter);
        GUIStyle cab = Estilo(GUI.skin.label, 15, TextAnchor.MiddleLeft, FontStyle.Bold);
        GUIStyle cel = Estilo(GUI.skin.label, 15, TextAnchor.MiddleLeft);
        GUIStyle msg = Estilo(GUI.skin.label, 13, TextAnchor.MiddleCenter);
        msg.wordWrap = true;
        GUIStyle boton = new GUIStyle(GUI.skin.button) { fontSize = 16 };

        GUI.Label(new Rect(r.x, r.y + 15, w, 30), "RESULTADOS - " + participante.ToUpper(), titulo);
        GUI.Label(new Rect(r.x, r.y + 48, w, 22),
                  System.DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "   |   Control: " + RegistroResultados.control, info);

        float[] col = { 30, 250, 370, 460, 545, 650 };
        string[] tit = { "Tarea", "Tiempo", "Aciertos", "Errores", "Precisión", "Recorrido" };
        float y = r.y + 85;
        for (int i = 0; i < col.Length; i++) GUI.Label(new Rect(r.x + col[i], y, 160, 26), tit[i], cab);
        y += 30;

        foreach (TareaBase t in tareas)
        {
            if (!Visible(t)) continue;
            bool ok = t.completada;
            GUI.Label(new Rect(r.x + col[0], y, 240, 26), (ok ? "<color=#66ff66>•</color> " : t.iniciada ? "<color=#ffcc66>•</color> " : "<color=#ff8080>•</color> ") + t.nombreTarea, cel);
            GUI.Label(new Rect(r.x + col[1], y, 110, 26), ok ? FormatoTiempo(t.tiempo) : t.Estado, cel);
            GUI.Label(new Rect(r.x + col[2], y, 90, 26), t.aciertos.ToString(), cel);
            GUI.Label(new Rect(r.x + col[3], y, 90, 26), t.errores.ToString(), cel);
            GUI.Label(new Rect(r.x + col[4], y, 120, 26), t.iniciada ? t.PrecisionFinal.ToString("F0") + "%" : "—", cel);
            GUI.Label(new Rect(r.x + col[5], y, 170, 26), t.iniciada ? t.RecorridoTotal.ToString("F0") + " cm" : "—", cel);
            y += 32;
        }

        int total, completas; float tiempoTotal, precProm; int errTotal;
        Resumen(out total, out completas, out tiempoTotal, out precProm, out errTotal);
        GUI.Label(new Rect(r.x + col[0], y + 4, 240, 26), "<b>TOTAL</b>", cel);
        GUI.Label(new Rect(r.x + col[1], y + 4, 110, 26), "<b>" + FormatoTiempo(tiempoTotal) + "</b>", cel);
        GUI.Label(new Rect(r.x + col[3], y + 4, 90, 26), "<b>" + errTotal + "</b>", cel);
        GUI.Label(new Rect(r.x + col[4], y + 4, 120, 26), "<b>" + precProm.ToString("F0") + "%</b>", cel);
        GUI.Label(new Rect(r.x + col[5], y + 4, 170, 26), "<b>" + RecorridoSesion().ToString("F0") + " cm</b>", cel);
        y += 40;

        if (!string.IsNullOrEmpty(mensajeReporte))
        {
            GUI.Label(new Rect(r.x + 20, y, w - 40, 26), mensajeReporte, msg);
            y += 30;
        }

        float bw = 185, bh = 42, gap = 14;
        float x0 = r.x + (w - (bw * 4 + gap * 3)) / 2f;
        float by = r.y + h - bh - 20;
        if (GUI.Button(new Rect(x0, by, bw, bh), "Descargar reporte", boton)) DescargarReporte();
        if (GUI.Button(new Rect(x0 + bw + gap, by, bw, bh), "Abrir en Excel", boton)) AbrirExcel();
        if (GUI.Button(new Rect(x0 + (bw + gap) * 2, by, bw, bh), "Abrir carpeta", boton)) AbrirCarpeta();
        if (GUI.Button(new Rect(x0 + (bw + gap) * 3, by, bw, bh), "Volver", boton)) pantalla = Pantalla.Final;
    }

    // ======================================================================
    //  RESUMEN Y REPORTE
    // ======================================================================
    void Resumen(out int total, out int completas, out float tiempoTotal, out float precProm, out int errTotal)
    {
        total = 0; completas = 0; tiempoTotal = 0f; errTotal = 0;
        float sumaPrec = 0f;
        foreach (TareaBase t in tareas)
        {
            if (!Visible(t)) continue;
            total++;
            errTotal += t.errores;
            sumaPrec += t.PrecisionFinal;   // las no iniciadas cuentan como 0
            if (t.completada) { completas++; tiempoTotal += t.tiempo; }
        }
        precProm = total > 0 ? sumaPrec / total : 0f;
    }

    float RecorridoSesion()
    {
        float r = 0f;
        foreach (TareaBase t in tareas) if (Visible(t)) r += t.RecorridoTotal;
        return r;
    }

    static string FormatoTiempo(float s)
    {
        int m = Mathf.FloorToInt(s / 60f);
        float seg = s - m * 60f;
        return m > 0 ? m + " min " + seg.ToString("F0") + " s" : s.ToString("F1") + " s";
    }

    string CarpetaReportes()
    {
        return Path.Combine(Path.GetDirectoryName(RegistroResultados.Ruta), "Reportes");
    }

    void DescargarReporte()
    {
        try
        {
            string dir = CarpetaReportes();
            Directory.CreateDirectory(dir);
            string limpio = participante;
            foreach (char c in Path.GetInvalidFileNameChars()) limpio = limpio.Replace(c, '_');
            limpio = limpio.Replace(' ', '_');
            string ruta = Path.Combine(dir, "Reporte_" + limpio + "_" + System.DateTime.Now.ToString("yyyy-MM-dd_HHmm") + ".html");
            File.WriteAllText(ruta, ReporteHTML(), new UTF8Encoding(true));
            ultimoReporte = ruta;
            mensajeReporte = "<color=#66ff66>Reporte guardado:</color> " + ruta;
            Application.OpenURL("file:///" + ruta.Replace("\\", "/"));   // lo abre en el navegador
            Debug.Log("Reporte guardado en: " + ruta);
        }
        catch (System.Exception e)
        {
            mensajeReporte = "<color=#ff8080>No se pudo guardar el reporte: " + e.Message + "</color>";
        }
    }

    // Excel bonito con TODAS las sesiones (se arma a partir de resultados.csv)
    void AbrirExcel()
    {
        try
        {
            string ruta = ExcelResultados.Generar(RegistroResultados.Ruta);
            mensajeReporte = "<color=#66ff66>Excel actualizado:</color> " + ruta;
            Application.OpenURL("file:///" + ruta.Replace("\\", "/"));
        }
        catch (FileNotFoundException)
        {
            mensajeReporte = "<color=#ffcc66>Todavía no hay resultados guardados. Termina al menos una tarea.</color>";
        }
        catch (IOException e)
        {
            mensajeReporte = "<color=#ff8080>No se pudo crear el Excel. Si lo tienes abierto, ciérralo y vuelve a intentar. (" + e.Message + ")</color>";
        }
        catch (System.Exception e)
        {
            mensajeReporte = "<color=#ff8080>No se pudo crear el Excel: " + e.Message + "</color>";
        }
    }

    void AbrirCarpeta()
    {
        string dir = CarpetaReportes();
        Directory.CreateDirectory(dir);
        Application.OpenURL("file:///" + dir.Replace("\\", "/"));
    }

    string ReporteHTML()
    {
        int total, completas; float tiempoTotal, precProm; int errTotal;
        Resumen(out total, out completas, out tiempoTotal, out precProm, out errTotal);

        StringBuilder sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang='es'><head><meta charset='utf-8'><title>Reporte - ")
          .Append(Html(participante)).Append("</title><style>")
          .Append("body{font-family:Segoe UI,Arial,sans-serif;max-width:820px;margin:40px auto;color:#1d2433;padding:0 16px}")
          .Append("h1{margin:0;color:#0b6b78}h2{margin:4px 0 24px;font-weight:400;color:#556}")
          .Append(".datos{display:flex;gap:16px;flex-wrap:wrap;margin:20px 0}")
          .Append(".tarjeta{flex:1;min-width:150px;background:#eef7f8;border-radius:10px;padding:14px 18px}")
          .Append(".tarjeta b{display:block;font-size:26px;color:#0b6b78}")
          .Append("table{width:100%;border-collapse:collapse;margin-top:10px}")
          .Append("th,td{padding:10px 12px;border-bottom:1px solid #d5dde3;text-align:left}")
          .Append("th{background:#0b6b78;color:#fff}tr.total td{font-weight:700;background:#f3f5f7}")
          .Append(".ok{color:#1e8e3e;font-weight:600}.inc{color:#d97a00;font-weight:600}.no{color:#c5221f;font-weight:600}")
          .Append(".pie{margin-top:30px;font-size:13px;color:#778}")
          .Append(".boton{float:right;background:#0b6b78;color:#fff;border:0;border-radius:8px;padding:10px 18px;font-size:15px;cursor:pointer}")
          .Append(".boton:hover{background:#09545e}")
          .Append("@media print{body{margin:10px auto}.boton{display:none}}</style></head><body>");

        sb.Append("<button class='boton' onclick='window.print()'>Guardar como PDF</button>");
        sb.Append("<h1>Reporte de entrenamiento laparoscópico</h1>");
        sb.Append("<h2>Simulador de caja de entrenamiento con realidad virtual</h2>");
        sb.Append("<p><b>Participante:</b> ").Append(Html(participante))
          .Append("<br><b>Fecha:</b> ").Append(System.DateTime.Now.ToString("dd/MM/yyyy HH:mm"))
          .Append("<br><b>Control:</b> ").Append(Html(RegistroResultados.control)).Append("</p>");

        sb.Append("<div class='datos'>")
          .Append("<div class='tarjeta'>Tareas completadas<b>").Append(completas).Append(" / ").Append(total).Append("</b></div>")
          .Append("<div class='tarjeta'>Tiempo total<b>").Append(FormatoTiempo(tiempoTotal)).Append("</b></div>")
          .Append("<div class='tarjeta'>Precisión promedio<b>").Append(precProm.ToString("F0")).Append("%</b></div>")
          .Append("<div class='tarjeta'>Errores totales<b>").Append(errTotal).Append("</b></div>")
          .Append("<div class='tarjeta'>Distancia recorrida<b>").Append(RecorridoSesion().ToString("F0")).Append(" cm</b></div>")
          .Append("</div>");

        sb.Append("<table><tr><th>Tarea</th><th>Estado</th><th>Tiempo</th><th>Aciertos</th><th>Errores</th><th>Precisión</th><th>Recorrido</th></tr>");
        foreach (TareaBase t in tareas)
        {
            if (!Visible(t)) continue;
            sb.Append("<tr><td>").Append(Html(t.nombreTarea)).Append("</td>")
              .Append(t.completada ? "<td class='ok'>Completada</td>" : t.iniciada ? "<td class='inc'>Incompleta</td>" : "<td class='no'>No iniciada</td>")
              .Append("<td>").Append(t.completada ? FormatoTiempo(t.tiempo) : t.iniciada ? FormatoTiempo(t.tiempo) + " (sin terminar)" : "—").Append("</td>")
              .Append("<td>").Append(t.aciertos).Append("</td>")
              .Append("<td>").Append(t.errores).Append("</td>")
              .Append("<td>").Append(t.iniciada ? t.PrecisionFinal.ToString("F0") + "%" : "—").Append("</td>")
              .Append("<td>").Append(!t.iniciada ? "—" : DosPinzas
                    ? t.RecorridoTotal.ToString("F0") + " cm<br><small>izq " + t.recorridoIzq.ToString("F0") + " / der " + t.recorridoDer.ToString("F0") + "</small>"
                    : t.RecorridoTotal.ToString("F0") + " cm").Append("</td></tr>");
        }
        sb.Append("<tr class='total'><td>TOTAL</td><td></td><td>").Append(FormatoTiempo(tiempoTotal))
          .Append("</td><td></td><td>").Append(errTotal).Append("</td><td>").Append(precProm.ToString("F0")).Append("%</td><td>")
          .Append(RecorridoSesion().ToString("F0")).Append(" cm</td></tr>");
        sb.Append("</table>");

        sb.Append("<p class='pie'>Precisión = aciertos / (aciertos + errores). La precisión promedio incluye todas las tareas; las no iniciadas cuentan como 0%. Recorrido = distancia que se movió la punta de las pinzas durante la tarea (menos es mejor: movimientos más eficientes). Generado por el simulador de entrenamiento laparoscópico.</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    static string Html(string s)
    {
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
