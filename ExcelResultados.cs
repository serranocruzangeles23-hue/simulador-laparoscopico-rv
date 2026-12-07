using UnityEngine;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

// Crea un Excel (.xlsx) a partir de resultados.csv:
//   Hoja "Sesiones": todas las tareas de todas las sesiones, con encabezado de color, filtros,
//                    columnas acomodadas y la precisión pintada (verde / amarillo / rojo).
//   Hoja "Resumen":  un renglón por participante (tareas, tiempo total, aciertos, errores, precisión promedio).
// Se guarda junto al CSV como "Resultados_Simulador.xlsx".
// Lo usa PanelTareas (botón "Abrir en Excel" en Ver resultados). 
public static class ExcelResultados
{
    public static string RutaExcel(string rutaCsv)
    {
        return Path.Combine(Path.GetDirectoryName(rutaCsv), "Resultados_Simulador.xlsx");
    }

    // Devuelve la ruta del Excel creado. Lanza una excepción si no se pudo (por ejemplo, si está abierto en Excel).
    public static string Generar(string rutaCsv)
    {
        if (!File.Exists(rutaCsv)) throw new FileNotFoundException("Todavía no hay resultados guardados (resultados.csv).");
        List<string[]> filas = LeerCsv(rutaCsv);
        if (filas.Count == 0) throw new IOException("El archivo de resultados está vacío.");

        string[] enc = filas[0];
        List<string[]> datos = filas.GetRange(1, filas.Count - 1);
        string ruta = RutaExcel(rutaCsv);
        string tmp = ruta + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);

        using (FileStream fs = new FileStream(tmp, FileMode.Create))
        using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Escribir(zip, "[Content_Types].xml", ContentTypes);
            Escribir(zip, "_rels/.rels", RelsRaiz);
            Escribir(zip, "xl/workbook.xml", Workbook);
            Escribir(zip, "xl/_rels/workbook.xml.rels", RelsWorkbook);
            Escribir(zip, "xl/styles.xml", Estilos);
            Escribir(zip, "xl/worksheets/sheet1.xml", HojaSesiones(enc, datos));
            Escribir(zip, "xl/worksheets/sheet2.xml", HojaResumen(enc, datos));
        }
        if (File.Exists(ruta)) File.Delete(ruta);   // si el Excel está abierto, aquí falla (se avisa en pantalla)
        File.Move(tmp, ruta);
        return ruta;
    }

    // CSV
    static List<string[]> LeerCsv(string ruta)
    {
        List<string[]> filas = new List<string[]>();
        string texto;
        using (FileStream fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (StreamReader sr = new StreamReader(fs, Encoding.UTF8)) texto = sr.ReadToEnd();
        foreach (string linea0 in texto.Replace("\r", "").Split('\n'))
        {
            string linea = linea0.Trim('﻿');
            if (linea.Trim().Length == 0 || linea.StartsWith("sep=")) continue;
            List<string> campos = new List<string>();
            StringBuilder sb = new StringBuilder();
            bool comillas = false;
            for (int i = 0; i < linea.Length; i++)
            {
                char c = linea[i];
                if (comillas)
                {
                    if (c == '"' && i + 1 < linea.Length && linea[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') comillas = false;
                    else sb.Append(c);
                }
                else if (c == '"') comillas = true;
                else if (c == ',') { campos.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(c);
            }
            campos.Add(sb.ToString());
            filas.Add(campos.ToArray());
        }
        return filas;
    }

    static int Col(string[] enc, string nombre)
    {
        for (int i = 0; i < enc.Length; i++) if (enc[i].Trim().ToLower() == nombre.ToLower()) return i;
        return -1;
    }

    static bool Num(string s, out double v)
    {
        return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    static string Bonito(string encabezado)
    {
        switch (encabezado.Trim())
        {
            case "Tiempo_s": return "Tiempo (s)";
            case "Precision_pct": return "Precisión (%)";
            case "Recorrido_cm": return "Recorrido (cm)";
            default: return encabezado.Replace('_', ' ');
        }
    }

    // Hoja 1: Sesiones
    // Estilos (índices de cellXfs en styles.xml):
    // 1 título · 2 subtítulo · 3 encabezado · 4 texto · 5 número entero · 6 segundos · 7 % verde · 8 % amarillo · 9 % rojo · 10 número decimal
    static string HojaSesiones(string[] enc, List<string[]> datos)
    {
        int nCol = enc.Length;
        int cTiempo = Col(enc, "Tiempo_s"), cPrec = Col(enc, "Precision_pct");
        StringBuilder sb = new StringBuilder();
        sb.Append(Cabecera);
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\" showGridLines=\"0\"><pane ySplit=\"4\" topLeftCell=\"A5\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        sb.Append("<cols>");
        for (int i = 0; i < nCol; i++)
        {
            string n = enc[i].Trim().ToLower();
            double w = n == "participante" || n == "tarea" ? 30 : n == "control" ? 15 : n == "fecha" ? 13 : 13;
            sb.Append("<col min=\"").Append(i + 1).Append("\" max=\"").Append(i + 1).Append("\" width=\"").Append(w.ToString(CultureInfo.InvariantCulture)).Append("\" customWidth=\"1\"/>");
        }
        sb.Append("</cols><sheetData>");

        sb.Append("<row r=\"1\" ht=\"28\" customHeight=\"1\">").Append(Texto("A1", "Resultados del simulador laparoscópico — BYMA Surgical", 1)).Append("</row>");
        sb.Append("<row r=\"2\">").Append(Texto("A2", "Actualizado: " + System.DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "   ·   " + datos.Count + " tareas registradas", 2)).Append("</row>");

        sb.Append("<row r=\"4\" ht=\"22\" customHeight=\"1\">");
        for (int i = 0; i < nCol; i++) sb.Append(Texto(Ref(i, 4), Bonito(enc[i]), 3));
        sb.Append("</row>");

        int r = 5;
        foreach (string[] f in datos)
        {
            sb.Append("<row r=\"").Append(r).Append("\" ht=\"18\" customHeight=\"1\">");
            for (int i = 0; i < nCol; i++)
            {
                string v = i < f.Length ? f[i] : "";
                double d;
                bool esFechaHora = i == Col(enc, "Fecha") || i == Col(enc, "Hora");
                if (!esFechaHora && Num(v, out d))
                {
                    int est = i == cTiempo ? 6 : i == cPrec ? (d >= 80 ? 7 : d >= 60 ? 8 : 9) : (d == System.Math.Floor(d) ? 5 : 10);
                    sb.Append(Numero(Ref(i, r), d, est));
                }
                else sb.Append(Texto(Ref(i, r), v, 4));
            }
            sb.Append("</row>");
            r++;
        }
        sb.Append("</sheetData>");
        if (datos.Count > 0) sb.Append("<autoFilter ref=\"A4:").Append(Ref(nCol - 1, r - 1)).Append("\"/>");
        sb.Append("<mergeCells count=\"2\"><mergeCell ref=\"A1:").Append(Ref(nCol - 1, 1)).Append("\"/><mergeCell ref=\"A2:").Append(Ref(nCol - 1, 2)).Append("\"/></mergeCells>");
        sb.Append(Margenes).Append("</worksheet>");
        return sb.ToString();
    }

    // Hoja 2: Resumen por participante
    class Suma { public int tareas, aciertos, errores; public double tiempo, prec; public string ultima = ""; }

    static string HojaResumen(string[] enc, List<string[]> datos)
    {
        int cPart = Col(enc, "Participante"), cTiempo = Col(enc, "Tiempo_s"), cAc = Col(enc, "Aciertos"),
            cErr = Col(enc, "Errores"), cPrec = Col(enc, "Precision_pct"), cFecha = Col(enc, "Fecha");
        List<string> orden = new List<string>();
        Dictionary<string, Suma> sumas = new Dictionary<string, Suma>();
        foreach (string[] f in datos)
        {
            string p = cPart >= 0 && cPart < f.Length ? f[cPart].Trim() : "Sin nombre";
            if (p.Length == 0) p = "Sin nombre";
            Suma s;
            if (!sumas.TryGetValue(p, out s)) { s = new Suma(); sumas[p] = s; orden.Add(p); }
            double d;
            s.tareas++;
            if (cTiempo >= 0 && cTiempo < f.Length && Num(f[cTiempo], out d)) s.tiempo += d;
            if (cAc >= 0 && cAc < f.Length && Num(f[cAc], out d)) s.aciertos += (int)d;
            if (cErr >= 0 && cErr < f.Length && Num(f[cErr], out d)) s.errores += (int)d;
            if (cPrec >= 0 && cPrec < f.Length && Num(f[cPrec], out d)) s.prec += d;
            if (cFecha >= 0 && cFecha < f.Length) s.ultima = f[cFecha];
        }

        string[] tit = { "Participante", "Tareas terminadas", "Tiempo total (s)", "Aciertos", "Errores", "Precisión promedio (%)", "Última fecha" };
        double[] anchos = { 30, 18, 17, 12, 12, 22, 14 };
        StringBuilder sb = new StringBuilder();
        sb.Append(Cabecera);
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\" showGridLines=\"0\"><pane ySplit=\"4\" topLeftCell=\"A5\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        sb.Append("<cols>");
        for (int i = 0; i < anchos.Length; i++)
            sb.Append("<col min=\"").Append(i + 1).Append("\" max=\"").Append(i + 1).Append("\" width=\"").Append(anchos[i].ToString(CultureInfo.InvariantCulture)).Append("\" customWidth=\"1\"/>");
        sb.Append("</cols><sheetData>");
        sb.Append("<row r=\"1\" ht=\"28\" customHeight=\"1\">").Append(Texto("A1", "Resumen por participante", 1)).Append("</row>");
        sb.Append("<row r=\"2\">").Append(Texto("A2", orden.Count + " participantes   ·   Precisión: verde ≥ 80 %, amarillo 60–79 %, rojo < 60 %", 2)).Append("</row>");
        sb.Append("<row r=\"4\" ht=\"22\" customHeight=\"1\">");
        for (int i = 0; i < tit.Length; i++) sb.Append(Texto(Ref(i, 4), tit[i], 3));
        sb.Append("</row>");
        int r = 5;
        foreach (string p in orden)
        {
            Suma s = sumas[p];
            double prom = s.tareas > 0 ? s.prec / s.tareas : 0;
            sb.Append("<row r=\"").Append(r).Append("\" ht=\"18\" customHeight=\"1\">")
              .Append(Texto(Ref(0, r), p, 4))
              .Append(Numero(Ref(1, r), s.tareas, 5))
              .Append(Numero(Ref(2, r), System.Math.Round(s.tiempo, 1), 6))
              .Append(Numero(Ref(3, r), s.aciertos, 5))
              .Append(Numero(Ref(4, r), s.errores, 5))
              .Append(Numero(Ref(5, r), System.Math.Round(prom, 1), prom >= 80 ? 7 : prom >= 60 ? 8 : 9))
              .Append(Texto(Ref(6, r), s.ultima, 4))
              .Append("</row>");
            r++;
        }
        sb.Append("</sheetData>");
        sb.Append("<mergeCells count=\"2\"><mergeCell ref=\"A1:G1\"/><mergeCell ref=\"A2:G2\"/></mergeCells>");
        sb.Append(Margenes).Append("</worksheet>");
        return sb.ToString();
    }

    // Ayudas XML 
    static string Ref(int col, int fila)
    {
        string letras = "";
        int c = col + 1;
        while (c > 0) { int m = (c - 1) % 26; letras = (char)('A' + m) + letras; c = (c - 1) / 26; }
        return letras + fila;
    }

    static string Esc(string s)
    {
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }

    static string Texto(string celda, string v, int estilo)
    {
        return "<c r=\"" + celda + "\" s=\"" + estilo + "\" t=\"inlineStr\"><is><t xml:space=\"preserve\">" + Esc(v) + "</t></is></c>";
    }

    static string Numero(string celda, double v, int estilo)
    {
        return "<c r=\"" + celda + "\" s=\"" + estilo + "\"><v>" + v.ToString("0.###", CultureInfo.InvariantCulture) + "</v></c>";
    }

    static void Escribir(ZipArchive zip, string nombre, string contenido)
    {
        ZipArchiveEntry e = zip.CreateEntry(nombre, System.IO.Compression.CompressionLevel.Optimal);
        using (StreamWriter w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(contenido);
    }

    const string Cabecera = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">";
    const string Margenes = "<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.6\" bottom=\"0.6\" header=\"0.3\" footer=\"0.3\"/>";

    const string ContentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
        "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
        "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
        "<Override PartName=\"/xl/worksheets/sheet2.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
        "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
        "</Types>";

    const string RelsRaiz = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
        "</Relationships>";

    const string Workbook = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
        "<sheets><sheet name=\"Sesiones\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"Resumen\" sheetId=\"2\" r:id=\"rId2\"/></sheets>" +
        
        "</workbook>";

    const string RelsWorkbook = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet2.xml\"/>" +
        "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
        "</Relationships>";

    // Colores: azul petróleo (como el reporte), verde/amarillo/rojo suaves para la precisión
    const string Estilos = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<numFmts count=\"3\">" +
        "<numFmt numFmtId=\"164\" formatCode=\"0.0&quot; s&quot;\"/>" +
        "<numFmt numFmtId=\"165\" formatCode=\"0&quot; %&quot;\"/>" +
        "<numFmt numFmtId=\"166\" formatCode=\"0.0\"/>" +
        "</numFmts>" +
        "<fonts count=\"5\">" +
        "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
        "<font><b/><sz val=\"16\"/><color rgb=\"FF0B6B78\"/><name val=\"Calibri\"/></font>" +
        "<font><i/><sz val=\"10\"/><color rgb=\"FF667788\"/><name val=\"Calibri\"/></font>" +
        "<font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font>" +
        "<font><b/><sz val=\"11\"/><color rgb=\"FF1D2433\"/><name val=\"Calibri\"/></font>" +
        "</fonts>" +
        "<fills count=\"6\">" +
        "<fill><patternFill patternType=\"none\"/></fill>" +
        "<fill><patternFill patternType=\"gray125\"/></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF0B6B78\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFD4EDDA\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFF3CD\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF8D7DA\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
        "</fills>" +
        "<borders count=\"2\">" +
        "<border><left/><right/><top/><bottom/><diagonal/></border>" +
        "<border><left style=\"thin\"><color rgb=\"FFD5DDE3\"/></left><right style=\"thin\"><color rgb=\"FFD5DDE3\"/></right>" +
        "<top style=\"thin\"><color rgb=\"FFD5DDE3\"/></top><bottom style=\"thin\"><color rgb=\"FFD5DDE3\"/></bottom><diagonal/></border>" +
        "</borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"11\">" +
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +                                                              // 0
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"><alignment vertical=\"center\"/></xf>" +              // 1 título
        "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +                                                  // 2 subtítulo
        "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" + // 3 encabezado
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" + // 4 texto
        "<xf numFmtId=\"1\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 5 entero
        "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 6 segundos
        "<xf numFmtId=\"165\" fontId=\"4\" fillId=\"3\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 7 % verde
        "<xf numFmtId=\"165\" fontId=\"4\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 8 % amarillo
        "<xf numFmtId=\"165\" fontId=\"4\" fillId=\"5\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 9 % rojo
        "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\"/></xf>" + // 10 decimal
        "</cellXfs>" +
        "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
        "</styleSheet>";
}
