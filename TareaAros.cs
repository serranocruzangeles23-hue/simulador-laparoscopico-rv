using UnityEngine;
using System.Collections.Generic;

// TAREA 2: poner los aros en los postes.
public class TareaAros : TareaBase
{
    public Rigidbody[] aros;
    public Transform[] postes;

    class Info { public Transform padre; public Vector3 pos; public Quaternion rot; public bool agarrado, contado; public float tSoltado = -1f; public float radio; }
    Info[] info;

    protected override string NombrePorDefecto { get { return "Aros en postes"; } }

    void Start()
    {
        if (aros == null || aros.Length == 0)
        {
            List<Rigidbody> l = new List<Rigidbody>();
            foreach (AroFisico a in GetComponentsInChildren<AroFisico>())
            {
                Rigidbody rb = a.GetComponent<Rigidbody>();
                if (rb != null) l.Add(rb);
            }
            aros = l.ToArray();
        }

        if (postes == null || postes.Length == 0)
        {
            List<Transform> l = new List<Transform>();
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t != transform && t.name.ToLower().Contains("poste") && t.GetComponent<Renderer>() != null) l.Add(t);
            postes = l.ToArray();
        }
        if (postes.Length == 0) Debug.LogWarning("TareaAros: no encontré los postes. Arrástralos al campo 'Postes'.");

        info = new Info[aros.Length];
        for (int i = 0; i < aros.Length; i++)
        {
            Transform t = aros[i].transform;
            AroFisico af = aros[i].GetComponent<AroFisico>();
            float r = af != null ? af.radio * t.lossyScale.x : 0.05f;
            info[i] = new Info { padre = t.parent, pos = t.position, rot = t.rotation, radio = r };
        }
    }

    bool EnPoste(int i)
    {
        Vector3 p = aros[i].transform.position;
        foreach (Transform poste in postes)
        {
            Bounds b = poste.GetComponent<Renderer>().bounds;
            float dx = p.x - b.center.x, dz = p.z - b.center.z;
            if (Mathf.Sqrt(dx * dx + dz * dz) < info[i].radio * 0.9f && p.y < b.max.y && p.y > b.min.y - 0.05f)
                return true;
        }
        return false;
    }

    void Update()
    {
        if (info == null || aros.Length == 0) return;
        int puestos = 0;

        for (int i = 0; i < aros.Length; i++)
        {
            if (aros[i] == null) continue;
            Transform t = aros[i].transform;
            bool agarr = t.GetComponentInParent<PinzaAgarre>() != null;   // está dentro de la pinza = agarrado

            if (agarr && !info[i].agarrado) { Iniciar(); Actividad(); info[i].tSoltado = -1f; }
            if (!agarr && info[i].agarrado) info[i].tSoltado = Time.time;
            info[i].agarrado = agarr;

            if (info[i].tSoltado > 0f && Time.time - info[i].tSoltado > 1f)
            {
                info[i].tSoltado = -1f;
                if (EnPoste(i)) { if (!info[i].contado) { Acierto(); info[i].contado = true; } }
                else { Error(); info[i].contado = false; }
            }

            if (!agarr && EnPoste(i)) puestos++;
        }

        int meta = Mathf.Max(1, Mathf.Min(aros.Length, postes.Length > 0 ? postes.Length : aros.Length));
        avance = Mathf.Clamp01((float)puestos / meta);
        detalleAvance = puestos + "/" + meta + " aros";
        if (iniciada && puestos >= meta) Completar();
    }

    protected override void ReiniciarTarea()
    {
        for (int i = 0; i < aros.Length; i++)
        {
            if (aros[i] == null) continue;
            Transform t = aros[i].transform;
            t.SetParent(info[i].padre, true);
            t.SetPositionAndRotation(info[i].pos, info[i].rot);
            aros[i].isKinematic = false;
            aros[i].linearVelocity = Vector3.zero;
            aros[i].angularVelocity = Vector3.zero;
            info[i].agarrado = false; info[i].contado = false; info[i].tSoltado = -1f;
        }
    }
}
