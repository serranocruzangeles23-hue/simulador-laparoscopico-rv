using UnityEngine;

// Crea un aro (anillo) hecho de cubos acomodados en círculo.
// Así el aro tiene un hueco real y puede entrar en un poste.
// Ponlo en un objeto vacío con tag "Agarrable". El aro aparece al dar Play
// (en la escena, sin Play, se dibuja un círculo amarillo de guía).
[RequireComponent(typeof(Rigidbody))]
public class AroFisico : MonoBehaviour
{
    public float radio = 0.05f;      // radio del aro (al centro del grosor)
    public float grosor = 0.02f;     // qué tan grueso es el borde
    public float alto = 0.02f;       // altura del aro
    public int segmentos = 12;       // cuántos cubitos forman el círculo
    public Material material;        // color del aro

    void Awake()
    {
        // largo de cada cubito, con traslape para que no queden huecos
        float largo = 2f * Mathf.PI * radio / segmentos * 1.15f;

        for (int i = 0; i < segmentos; i++)
        {
            float ang = i * 360f / segmentos;
            Quaternion rot = Quaternion.Euler(0f, ang, 0f);

            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s.name = "Segmento" + i;
            s.tag = gameObject.tag;  // para que la pinza lo reconozca como Agarrable
            s.transform.SetParent(transform, false);
            s.transform.localRotation = rot;
            s.transform.localPosition = rot * new Vector3(radio, 0f, 0f);
            s.transform.localScale = new Vector3(grosor, alto, largo);

            if (material != null)
                s.GetComponent<Renderer>().sharedMaterial = material;
        }
    }

    // Guía visual en la escena (sin Play)
    void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.matrix = transform.localToWorldMatrix;
        int n = 24;
        for (int i = 0; i < n; i++)
        {
            float a1 = i * Mathf.PI * 2f / n;
            float a2 = (i + 1) * Mathf.PI * 2f / n;
            Gizmos.DrawLine(new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radio,
                            new Vector3(Mathf.Cos(a2), 0, Mathf.Sin(a2)) * radio);
        }
    }
}
