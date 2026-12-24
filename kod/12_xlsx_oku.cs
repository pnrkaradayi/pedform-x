// Minimal xlsx reader: turns each sheet into a semicolon file. No external library.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

public static class Xlsx
{
    static string Read(ZipArchive z, string name) { var e = z.Entries.FirstOrDefault(q => q.FullName == name); if (e == null) return null; using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd(); }

    public static string Dump(string file, string outDir)
    {
        Directory.CreateDirectory(outDir); var log = new StringBuilder();
        using (var z = ZipFile.OpenRead(file))
        {
            var ss = new List<string>(); string s = Read(z, "xl/sharedStrings.xml");
            if (s != null) { var d = new XmlDocument(); d.LoadXml(s); foreach (XmlNode si in d.DocumentElement.ChildNodes) ss.Add(string.Join("", si.SelectNodes(".//*[local-name()='t']").Cast<XmlNode>().Select(t => t.InnerText))); }
            var names = new Dictionary<string, string>(); var wb = new XmlDocument(); wb.LoadXml(Read(z, "xl/workbook.xml")); var rel = new XmlDocument(); rel.LoadXml(Read(z, "xl/_rels/workbook.xml.rels"));
            var rid = rel.DocumentElement.ChildNodes.Cast<XmlNode>().ToDictionary(n => n.Attributes["Id"].Value, n => n.Attributes["Target"].Value.TrimStart('/').Replace("worksheets/", "xl/worksheets/"));
            foreach (XmlNode sh in wb.DocumentElement.SelectNodes(".//*[local-name()='sheet']"))
            { string id = sh.Attributes.Cast<XmlAttribute>().First(a => a.LocalName == "id").Value; names[rid[id]] = sh.Attributes["name"].Value; }

            foreach (var kv in names)
            {
                string xml = Read(z, kv.Key) ?? Read(z, "xl/" + kv.Key); if (xml == null) { log.AppendLine(kv.Value + ": bulunamadi"); continue; }
                var doc = new XmlDocument(); doc.LoadXml(xml); var rows = new List<string[]>(); int maxc = 0;
                foreach (XmlNode row in doc.DocumentElement.SelectNodes(".//*[local-name()='row']"))
                {
                    var cells = new Dictionary<int, string>();
                    foreach (XmlNode c in row.ChildNodes)
                    {
                        var r = c.Attributes["r"]; if (r == null) continue; int col = 0; foreach (char ch in r.Value) { if (ch >= 'A' && ch <= 'Z') col = col * 26 + (ch - 'A' + 1); else break; }
                        var t = c.Attributes["t"]; var v = c.SelectSingleNode("./*[local-name()='v']"); string val;
                        if (t != null && t.Value == "s") val = v == null ? "" : ss[int.Parse(v.InnerText)];
                        else if (t != null && t.Value == "inlineStr") val = string.Join("", c.SelectNodes(".//*[local-name()='t']").Cast<XmlNode>().Select(q => q.InnerText));
                        else val = v == null ? "" : v.InnerText;
                        cells[col - 1] = val.Replace(';', ',').Replace("\n", " "); maxc = Math.Max(maxc, col);
                    }
                    rows.Add(Enumerable.Range(0, maxc).Select(i => cells.ContainsKey(i) ? cells[i] : "").ToArray());
                }
                string f = Path.Combine(outDir, Regex.Replace(kv.Value, "[^A-Za-z0-9_-]+", "_") + ".csv");
                File.WriteAllLines(f, rows.Select(r => string.Join(";", r.Concat(Enumerable.Repeat("", Math.Max(0, maxc - r.Length))))), new UTF8Encoding(true));
                log.AppendLine("SAYFA \"" + kv.Value + "\": " + rows.Count + " satir, " + maxc + " sutun -> " + Path.GetFileName(f));
                for (int i = 0; i < Math.Min(3, rows.Count); i++) log.AppendLine("   " + string.Join(" | ", rows[i].Take(14)).Substring(0, Math.Min(360, string.Join(" | ", rows[i].Take(14)).Length)));
            }
        }
        return log.ToString();
    }
}
