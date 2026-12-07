using UnityEngine;
using System.Collections.Generic;

// Evita que los cubos y los aros se pierdan debajo del piso o fuera de la caja.
//  - Si un objeto queda (aunque sea un poquito) debajo del piso, lo sube y lo deja encima.
//  - Si se cayó muy abajo o salió volando lejos, regresa a donde estaba al iniciar.
public class ProteccionObjetos : MonoBehaviour
{
    [Header("Piso (se detecta solo)")]
    public bool detectarPisoSolo = true;
    public float alturaPiso = 0f;           // si quitas detectarPisoSolo, pon aquí la altura (Y) del piso
    [Tooltip("Solo para ver: qué objeto reconoció como piso")]
    public string pisoDetectado;

    [Header("Ajustes")]
    public float distanciaMaxima = 2f;      // si se aleja más que esto de donde empezó, regresa
    public float caidaMaxima = 0.15f;       // si cae más que esto debajo del piso, regresa a su lugar

    class Info { public Rigidbody rb; public Vector3 pos; public Quaternion rot; }
    readonly List<Info> objetos = new List<Info>();

    void Start()
    {
        if (detectarPisoSolo)
        {
            alturaPiso = PisoSimulador.Altura(transform.position, out pisoDetectado);
            Debug.Log("ProteccionObjetos: piso = " + pisoDetectado + "  (Y = " + alturaPiso.ToString("F3") + ")");
        }

        HashSet<Rigidbody> vistos = new HashSet<Rigidbody>();
        foreach (Rigidbody rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
        {
            if (rb == null || vistos.Contains(rb)) continue;
            if (!rb.CompareTag("Agarrable") && rb.GetComponent<AroFisico>() == null) continue;
            if (rb.GetComponent<PinzaAgarre>() != null) continue;
            vistos.Add(rb);
            // Detección continua: evita que atraviesen el piso cuando caen rápido
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            objetos.Add(new Info { rb = rb, pos = rb.transform.position, rot = rb.transform.rotation });
        }
    }

    void FixedUpdate()
    {
        foreach (Info o in objetos)
        {
            if (o.rb == null || !o.rb.gameObject.activeInHierarchy) continue;   // su entorno está escondido
            Transform t = o.rb.transform;
            if (t.GetComponentInParent<PinzaAgarre>() != null) continue;   // lo tiene la pinza

            float minY = MinY(t);
            bool lejos = (t.position - o.pos).sqrMagnitude > distanciaMaxima * distanciaMaxima;
            bool muyAbajo = minY < alturaPiso - caidaMaxima;

            if (lejos || muyAbajo)
            {
                // Regresa a su lugar de inicio
                Colocar(o.rb, o.pos, o.rot);
            }
            else if (minY < alturaPiso - 0.002f)
            {
                // Quedó un poco metido en el piso
                Vector3 p = t.position;
                p.y += (alturaPiso - minY) + 0.002f;
                Colocar(o.rb, p, t.rotation);
            }
        }
    }

    static void Colocar(Rigidbody rb, Vector3 pos, Quaternion rot)
    {
        bool kin = rb.isKinematic;
        if (!kin) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        rb.transform.SetPositionAndRotation(pos, rot);
        rb.position = pos; rb.rotation = rot;
    }

    static float MinY(Transform t)
    {
        float m = float.MaxValue;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            if (r.enabled) m = Mathf.Min(m, r.bounds.min.y);
        return m == float.MaxValue ? t.position.y : m;
    }
}

// Busca la altura del piso de la caja. Lo usan ProteccionObjetos y ControlTrocar.
public static class PisoSimulador
{
    public static float Altura(Vector3 desde, out string nombre)
    {
        // 1) Un objeto con collider que se llame "piso", "suelo" o "floor" (el más grande)
        Collider mejor = null; float area = 0f;
        foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger) continue;
            string n = c.name.ToLower();
            if (!(n.Contains("piso") || n.Contains("suelo") || n.Contains("floor"))) continue;
            float a = c.bounds.size.x * c.bounds.size.z;
            if (a > area) { area = a; mejor = c; }
        }
        if (mejor != null) { nombre = mejor.name; return mejor.bounds.max.y; }

        // 2) Si no hay, lanza un rayo hacia abajo y toma lo primero que no se mueva
        RaycastHit[] hits = Physics.RaycastAll(desde + Vector3.up * 0.5f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (h.collider.attachedRigidbody != null) continue;               // cubos, aros, pinzas
            if (h.collider.GetComponentInParent<ControlTrocar>() != null) continue;
            nombre = h.collider.name + " (por rayo)";
            return h.point.y;
        }
        nombre = "NO ENCONTRADO (usa alturaPiso a mano)";
        return 0f;
    }
}
