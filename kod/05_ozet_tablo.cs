// Final preliminary table: crude OR, within-drug OR, and within-drug OR after collapsing same-day report batches.
// Benjamini-Hochberg q values are computed over all main comparisons (3 oral forms x 7 problem domains).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class FaersSummary
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return double.IsNaN(v) ? "" : v.ToString("0.000", IC); }

    static double P(FaersAnalysis.Est e) // two-sided p from the log-OR and its CI
    {
        if (double.IsNaN(e.Or)) return 1;
        double se = (Math.Log(e.Hi) - Math.Log(e.Lo)) / 3.92, z = Math.Abs(Math.Log(e.Or) / se);
        double t = 1 / (1 + 0.2316419 * z), d = Math.Exp(-z * z / 2) / Math.Sqrt(2 * Math.PI);
        return 2 * d * t * (0.319381530 + t * (-0.356563782 + t * (1.781477937 + t * (-1.821255978 + t * 1.330274429))));
    }

    public static string Run(string cleanDir, string outDir)
    {
        var all = FaersAnalysis.Load(cleanDir, new StringBuilder(), new Dictionary<string, int>());
        var solid = new[] { "Tablet", "Uzatilmis tablet", "Kapsul" }; var forms = new[] { "Esnek kati", "Oral sivi", "Oral toz" };
        var main = new[] { "TAT", "YUTMA", "HAZIRLAMA", "UYGULAMA", "DOZ", "URUN", "CIHAZ" }; var extra = new[] { "OGURME", "KONTROL" };
        var rows = new List<object[]>();
        foreach (var x in forms) foreach (var d in main.Concat(extra))
        {
            var sub = all.Where(c => c.Form == x || solid.Contains(c.Form)).ToList();
            Func<FaersAnalysis.Case, bool> ex = c => c.Form == x; Func<FaersAnalysis.Case, string> st = c => c.Drug + "|" + c.S;
            var crude = FaersAnalysis.MH(sub, ex, d, c => ""); var within = FaersAnalysis.MH(sub, ex, d, st);
            var seen = new HashSet<string>();
            var thin = sub.Where(c => !c.Y[d] || seen.Add(c.Drug + "|" + c.Form + "|" + c.Day)).ToList();
            var th = FaersAnalysis.MH(thin, ex, d, st);
            rows.Add(new object[] { x, d, crude, within, th, P(th) });
        }
        var m = rows.Where(r => main.Contains((string)r[1])).OrderBy(r => (double)r[5]).ToList(); var q = new Dictionary<object[], double>(); double run = 1;
        for (int i = m.Count - 1; i >= 0; i--) { run = Math.Min(run, (double)m[i][5] * m.Count / (i + 1)); q[m[i]] = run; }
        var csv = new List<string> { "sekil;sorun;ham_OR;ham_alt;ham_ust;ilac_ici_OR;alt;ust;x_vaka;ref_vaka;kume_tek_OR;kume_alt;kume_ust;kume_x_vaka;kume_ref_vaka;p;q_BH" };
        foreach (var r in rows)
        {
            var c = (FaersAnalysis.Est)r[2]; var w = (FaersAnalysis.Est)r[3]; var t = (FaersAnalysis.Est)r[4];
            csv.Add(string.Join(";", new[] { (string)r[0], (string)r[1], F(c.Or), F(c.Lo), F(c.Hi), F(w.Or), F(w.Lo), F(w.Hi), w.A.ToString(), w.C.ToString(),
                F(t.Or), F(t.Lo), F(t.Hi), t.A.ToString(), t.C.ToString(), ((double)r[5]).ToString("0.0E+0", IC), q.ContainsKey(r) ? q[r].ToString("0.0000", IC) : "" }));
        }
        File.WriteAllLines(Path.Combine(outDir, "tablo1_ana_sonuc.csv"), csv, new UTF8Encoding(true));
        return string.Join("\n", csv);
    }
}
