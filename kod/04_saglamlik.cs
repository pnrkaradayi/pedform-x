// Robustness checks for the within-drug comparisons (compile together with 03_analiz.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class FaersRobust
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "0.00" : "0.0", IC); }

    public static string Run(string cleanDir, string outDir)
    {
        var log = new StringBuilder(); var all = FaersAnalysis.Load(cleanDir, new StringBuilder(), new Dictionary<string, int>());
        var solid = new[] { "Tablet", "Uzatilmis tablet", "Kapsul" };
        var tests = new[] {
            Tuple.Create("Esnek kati", "TAT"), Tuple.Create("Esnek kati", "OGURME"), Tuple.Create("Esnek kati", "UYGULAMA"), Tuple.Create("Esnek kati", "KONTROL"),
            Tuple.Create("Oral sivi", "TAT"), Tuple.Create("Oral sivi", "OGURME"), Tuple.Create("Oral sivi", "UYGULAMA"), Tuple.Create("Oral sivi", "URUN"), Tuple.Create("Oral sivi", "DOZ"), Tuple.Create("Oral sivi", "KONTROL"),
            Tuple.Create("Oral toz", "HAZIRLAMA"), Tuple.Create("Oral toz", "URUN"), Tuple.Create("Oral toz", "OGURME"), Tuple.Create("Oral toz", "KONTROL") };
        var subsets = new Dictionary<string, Func<FaersAnalysis.Case, bool>> {
            { "Tumu", c => true }, { "ABD", c => c.Us == "ABD" }, { "ABD disi", c => c.Us != "ABD" },
            { "Saglik calisani", c => c.Rep == "Saglik calisani" }, { "Yakin/tuketici", c => c.Rep == "Yakin/tuketici" },
            { "2-5 yas", c => c.AgeG == "2-5" }, { "6-11 yas", c => c.AgeG == "6-11" }, { "2014-18", c => c.Per == "2014-18" }, { "2019-26", c => c.Per != "2014-18" } };
        var csv = new List<string> { "sekil_vs_klasik_kati;sorun;alt_grup;x_vaka;x_N;ref_vaka;ref_N;OR;alt;ust" };
        foreach (var t in tests)
        {
            string x = t.Item1, d = t.Item2; var row = new List<string>();
            foreach (var s in subsets)
            {
                var sub = all.Where(c => (c.Form == x || solid.Contains(c.Form)) && s.Value(c));
                var e = FaersAnalysis.MH(sub, c => c.Form == x, d, c => c.Drug + "|" + c.S);
                csv.Add(string.Join(";", new[] { x, d, s.Key, e.A.ToString(), e.N1.ToString(), e.C.ToString(), e.N0.ToString(), F(e.Or), F(e.Lo), F(e.Hi) }));
                row.Add(s.Key + " " + F(e.Or) + " (" + F(e.Lo) + "-" + F(e.Hi) + ") " + e.A + "v" + e.C);
            }
            // finer age control: single year of age instead of age group
            var f = FaersAnalysis.MH(all.Where(c => c.Form == x || solid.Contains(c.Form)), c => c.Form == x, d, c => c.Drug + "|" + c.AgeY + "|" + c.Rep + "|" + c.Us);
            csv.Add(string.Join(";", new[] { x, d, "tek tek yas ile", f.A.ToString(), f.N1.ToString(), f.C.ToString(), f.N0.ToString(), F(f.Or), F(f.Lo), F(f.Hi) }));
            row.Add("tek-yas " + F(f.Or) + " (" + F(f.Lo) + "-" + F(f.Hi) + ") " + f.A + "v" + f.C);
            log.AppendLine(x + " / " + d + ": " + string.Join(" | ", row));
            // which drugs carry the signal
            var g = all.Where(c => c.Form == x || solid.Contains(c.Form)).GroupBy(c => c.Drug).Where(q => q.Any(c => c.Form == x) && q.Any(c => c.Form != x))
                .Select(q => new { q.Key, a = q.Count(c => c.Form == x && c.Y[d]), n = q.Count(c => c.Form == x), c0 = q.Count(c => c.Form != x && c.Y[d]), m = q.Count(c => c.Form != x) }).Where(q => q.a + q.c0 > 0).OrderByDescending(q => q.a + q.c0).Take(8);
            if (d != "KONTROL") log.AppendLine("    ilaclar: " + string.Join("; ", g.Select(q => q.Key + " " + q.a + "/" + q.n + " v " + q.c0 + "/" + q.m)));
        }
        // duplicates left behind? share of the taste cases with identical drug + receipt day
        var tat = all.Where(c => c.Y["TAT"]).ToList();
        log.AppendLine("tat vakasi " + tat.Count + "; ayni ilac+ayni gun kumesi (>=3): " + tat.GroupBy(c => c.Drug + "|" + c.Day).Where(q => q.Count() >= 3).Sum(q => q.Count()));
        var tec = all.Where(c => c.Y["UYGULAMA"] && (solid.Contains(c.Form) || c.Form == "Oral sivi")).ToList();
        log.AppendLine("uygulama vakasi (oral) " + tec.Count + "; ayni ilac+ayni gun kumesi (>=3): " + tec.GroupBy(c => c.Drug + "|" + c.Day).Where(q => q.Count() >= 3).Sum(q => q.Count()));
        File.WriteAllLines(Path.Combine(outDir, "tablo5_saglamlik.csv"), csv, new UTF8Encoding(true));
        return log.ToString();
    }
}
