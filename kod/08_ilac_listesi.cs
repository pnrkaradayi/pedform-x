// Drug-level table for the molecule layer (compile with 03_analiz.cs).
// Same inclusion rule as the pilot: oral forms, at least one classic solid and one other form, >=10 cases.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class DrugTable
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    public static readonly string[] Solid = { "Tablet", "Uzatilmis tablet", "Kapsul" };
    public static readonly string[] Flex = { "Esnek kati", "Oral sivi", "Oral toz" };

    public static List<FaersAnalysis.Case> Oral(string dir)
    {
        var all = FaersAnalysis.Load(dir, new StringBuilder(), new Dictionary<string, int>()).Where(x => Solid.Contains(x.Form) || Flex.Contains(x.Form)).ToList();
        var ok = new HashSet<string>(all.GroupBy(x => x.Drug).Where(g => g.Any(x => Solid.Contains(x.Form)) && g.Any(x => Flex.Contains(x.Form)) && g.Count() >= 10).Select(g => g.Key));
        return all.Where(x => ok.Contains(x.Drug)).ToList();
    }

    // median single dose in mg, taken from the reports of the included cases
    public static Dictionary<string, double> DoseMg(string dir, List<FaersAnalysis.Case> c)
    {
        var drug = c.ToDictionary(x => x.Id, x => x.Drug); var v = new Dictionary<string, List<double>>(); var seen = new HashSet<string>();
        foreach (var l in File.ReadLines(Path.Combine(dir, "ilac.tsv")).Skip(1))
        {
            var a = l.Split('\t'); string g; if (a[2] != "PS" || !drug.TryGetValue(a[0], out g) || !seen.Add(a[0])) continue;
            double d; if (!double.TryParse(a[8], NumberStyles.Any, IC, out d) || d <= 0) continue;
            string u = a[9].Trim().ToUpperInvariant(); double k = u == "MG" ? 1 : u == "G" || u == "GM" ? 1000 : u == "UG" || u == "MCG" ? 0.001 : 0; if (k == 0) continue;
            List<double> x; if (!v.TryGetValue(g, out x)) v[g] = x = new List<double>(); x.Add(d * k);
        }
        return v.Where(k => k.Value.Count >= 3).ToDictionary(k => k.Key, k => { k.Value.Sort(); return k.Value[k.Value.Count / 2]; });
    }

    public static string Export(string dir, string outFile)
    {
        var c = Oral(dir); var dose = DoseMg(dir, c); var o = new List<string> { "etken;vaka;klasik;esnek;sivi;toz;tat;ogurme;urun;doz_mg" };
        foreach (var g in c.GroupBy(x => x.Drug).OrderByDescending(g => g.Count()))
            o.Add(string.Join(";", new[] { g.Key.Replace(';', ','), g.Count().ToString(), g.Count(x => Solid.Contains(x.Form)).ToString(), g.Count(x => x.Form == Flex[0]).ToString(), g.Count(x => x.Form == Flex[1]).ToString(), g.Count(x => x.Form == Flex[2]).ToString(),
                g.Count(x => x.Y["TAT"]).ToString(), g.Count(x => x.Y["OGURME"]).ToString(), g.Count(x => x.Y["URUN"]).ToString(), dose.ContainsKey(g.Key) ? dose[g.Key].ToString("0.###", IC) : "" }));
        File.WriteAllLines(outFile, o, new UTF8Encoding(true));
        return "vaka " + c.Count + ", ilac " + (o.Count - 1) + ", dozu bilinen " + dose.Count + ", birlesik ilac " + c.Select(x => x.Drug).Distinct().Count(x => x.Contains("\\"));
    }
}
