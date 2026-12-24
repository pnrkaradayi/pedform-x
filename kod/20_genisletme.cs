// What each cohort restriction actually costs, measured rather than assumed.
// Compile with 03_analiz.cs + 07_pilot_hibrit.cs + 15_pedformx2.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

public static class Genisletme
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static readonly string[] SOLID = { "Tablet", "Uzatilmis tablet", "Kapsul" };
    static readonly string[] DOM = { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" };

    static string Row(string label, IEnumerable<FaersAnalysis.Case> c, int g)
    {
        var l = c.ToList();
        var sb = new StringBuilder();
        sb.Append(label.PadRight(42)).Append(l.Count.ToString("N0", IC).PadLeft(9))
          .Append(("" + (g < 0 ? "-" : g.ToString())).PadLeft(7));
        foreach (string d in DOM) sb.Append(l.Count(x => x.Y[d]).ToString("N0", IC).PadLeft(8));
        return sb.ToString();
    }

    public static string Scan(string dir)
    {
        var all = FaersAnalysis.Load(dir, new StringBuilder(), new Dictionary<string, int>());
        var FN = HybridPilot.FN;
        var o = new StringBuilder();
        o.AppendLine("".PadRight(42) + "vaka".PadLeft(9) + "ilac".PadLeft(7) + string.Concat(DOM.Select(d => d.PadLeft(8))));
        o.AppendLine(new string('-', 42 + 9 + 7 + 8 * DOM.Length));

        o.AppendLine(Row("0) yuklenen tum pediatrik vaka", all, all.Select(x => x.Drug).Distinct().Count()));

        // which forms are being thrown away
        var kept = all.Where(x => SOLID.Contains(x.Form) || FN.Contains(x.Form)).ToList();
        o.AppendLine(Row("1) alti sekil sinifindan biri", kept, kept.Select(x => x.Drug).Distinct().Count()));

        var lost = all.Where(x => !(SOLID.Contains(x.Form) || FN.Contains(x.Form))).ToList();
        o.AppendLine();
        o.AppendLine("adim 1'de dusen " + lost.Count.ToString("N0", IC) + " vakanin sekilleri:");
        foreach (var g in lost.GroupBy(x => string.IsNullOrEmpty(x.Form) ? "(bos/eslenemeyen)" : x.Form)
                              .OrderByDescending(g => g.Count()).Take(12))
            o.AppendLine("   " + g.Key.PadRight(30) + g.Count().ToString("N0", IC).PadLeft(8)
                + "   bu sekilde TAT vakasi: " + g.Count(x => x.Y["TAT"]));
        o.AppendLine();

        // the design restriction, then the min threshold
        foreach (int min in new[] { 1, 2, 3, 5, 10 })
        {
            var ok = new HashSet<string>(kept.GroupBy(x => x.Drug)
                .Where(g => g.Any(x => SOLID.Contains(x.Form)) && g.Any(x => FN.Contains(x.Form)) && g.Count() >= min)
                .Select(g => g.Key));
            var c = kept.Where(x => ok.Contains(x.Drug));
            o.AppendLine(Row("2) her iki kol + ilac basina >=" + min + " vaka", c, ok.Count));
        }

        // how much of each domain sits in the child-oriented arms, at the two extremes
        o.AppendLine();
        foreach (int min in new[] { 1, 10 })
        {
            var ok = new HashSet<string>(kept.GroupBy(x => x.Drug)
                .Where(g => g.Any(x => SOLID.Contains(x.Form)) && g.Any(x => FN.Contains(x.Form)) && g.Count() >= min)
                .Select(g => g.Key));
            var c = kept.Where(x => ok.Contains(x.Drug)).ToList();
            o.AppendLine("min=" + min + " icin sonuc vakalarinin sekil dagilimi [klasik/esnek/sivi/toz]:");
            foreach (string d in DOM)
            {
                var s = c.Where(x => x.Y[d]).ToList();
                o.AppendLine("   " + d.PadRight(11) + s.Count.ToString().PadLeft(6) + "  ["
                    + s.Count(x => SOLID.Contains(x.Form)) + "/" + s.Count(x => x.Form == FN[0]) + "/"
                    + s.Count(x => x.Form == FN[1]) + "/" + s.Count(x => x.Form == FN[2]) + "]");
            }
        }
        return o.ToString();
    }

    // Specificity check. "Product taste abnormal" is a property of the product and should differ by
    // form; dysgeusia is a disorder of the patient's sense of taste, which the molecule can cause
    // systemically and which the within-ingredient design holds fixed. If the palatability signal were
    // a reporting artefact that inflates every taste-related term, both would move together.
    public static string Specificity(string dir, string outDir, double[] w, int trees)
    {
        var P = PedFormX.Build(dir, 10, 40, null); var D = P.D;
        var o = new StringBuilder();
        var FN = HybridPilot.FN;

        int nT = D.Y["TAT"].Sum(v => (int)v), nD = D.Y["DISGEZI"].Sum(v => (int)v);
        int both = 0; for (int i = 0; i < D.N; i++) if (D.Y["TAT"][i] == 1 && D.Y["DISGEZI"][i] == 1) both++;
        o.AppendLine("kohort vaka=" + D.N + " ilac=" + D.G);
        o.AppendLine("TAT vakasi=" + nT + "  DISGEZI vakasi=" + nD + "  ikisi birden=" + both);
        o.AppendLine("sekil dagilimi [klasik/esnek/sivi/toz]:");
        foreach (string k in new[] { "TAT", "DISGEZI" })
        {
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0;
            for (int i = 0; i < D.N; i++)
                if (D.Y[k][i] == 1)
                {
                    if (D.X[0][i] == 1) c1++; else if (D.X[1][i] == 1) c2++; else if (D.X[2][i] == 1) c3++; else c0++;
                }
            o.AppendLine("   " + k.PadRight(9) + " [" + c0 + "/" + c1 + "/" + c2 + "/" + c3 + "]");
        }

        var nc = new PedFormX.Est[P.NC.Count];
        Parallel.For(0, P.NC.Count, k => nc[k] = PedFormX.Learn(D, P.NC[k], trees, 3));
        var nu = new PedFormX.Null[3];
        for (int f = 0; f < 3; f++)
            nu[f] = PedFormX.FitNull(nc.Select(e => PedFormX.Stack(e, w, f)).ToArray(), nc.Select(e => e.Se[f]).ToArray());

        var csv = new List<string> { "domain;form;cases;OR;lo;hi;p" };
        foreach (string k in new[] { "TAT", "DISGEZI" })
        {
            var e = PedFormX.Learn(D, D.Y[k], trees, 3);
            int n = D.Y[k].Sum(v => (int)v);
            for (int f = 0; f < 3; f++)
            {
                var c = PedFormX.Calibrate(PedFormX.Stack(e, w, f), e.Se[f], nu[f]);
                csv.Add(string.Join(";", new[] { k, FN[f], n.ToString(),
                    Math.Exp(c.Th).ToString("0.00", IC), Math.Exp(c.Lo).ToString("0.00", IC),
                    Math.Exp(c.Hi).ToString("0.00", IC), c.P.ToString("0.000", IC) }));
            }
        }
        File.WriteAllText(Path.Combine(outDir, "ozgulluk_kontrolu.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        o.AppendLine(); o.AppendLine(string.Join("\r\n", csv));
        return o.ToString();
    }
}
