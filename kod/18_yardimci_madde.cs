// Excipient layer. Compile with 03_analiz.cs + 07_pilot_hibrit.cs + 15_pedformx2.cs.
//
// Step A  IndexNdc   : stream the 236 MB openFDA NDC directory, keep oral products of the cohort
//                      ingredients, write product_ndc -> ingredient, form group.
// Step B  (PowerShell) query the openFDA label API per ingredient, save inactive-ingredient text.
// Step C  Profile    : join, classify excipients, write the ingredient x form profile.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class Excipient
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;

    static readonly Regex Salt = new Regex(
        "\\b(HYDROCHLORIDE|DIHYDROCHLORIDE|HCL|HYDROBROMIDE|SODIUM|DISODIUM|POTASSIUM|CALCIUM|MAGNESIUM|" +
        "SULFATE|SULPHATE|PHOSPHATE|MALEATE|MESYLATE|DIMESYLATE|TARTRATE|SUCCINATE|FUMARATE|ACETATE|CITRATE|" +
        "BESYLATE|TRIHYDRATE|DIHYDRATE|MONOHYDRATE|HEMIHYDRATE|HYDRATE|ANHYDROUS|PROXETIL|AXETIL|MEDOXOMIL|" +
        "MOFETIL|TOSYLATE|NITRATE|PROPIONATE|FUROATE|BITARTRATE|VALERATE|XINAFOATE|PAMOATE)\\b", RegexOptions.Compiled);

    public static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.ToUpperInvariant().Replace('\\', '/');
        s = Regex.Replace(s, "\\([^)]*\\)", " ");
        s = Salt.Replace(s, " ");
        s = Regex.Replace(s, "[^A-Z/ ]", " ");
        var parts = s.Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                     .Where(p => p.Length > 2).Distinct().OrderBy(p => p, StringComparer.Ordinal);
        return string.Join(" ", parts);
    }

    // ---- form groups, from the NDC dosage_form string ----
    public static string FormGroup(string df)
    {
        if (string.IsNullOrEmpty(df)) return "";
        string d = df.ToUpperInvariant();
        if (d.Contains("CHEWABLE") || d.Contains("ORALLY DISINTEGRATING") || d.Contains("DISINTEGRATING")
            || d.Contains("FILM") && !d.Contains("FILM COATED") || d.Contains("LOZENGE") || d.Contains("WAFER")
            || d.Contains("TROCHE") || d.Contains("GUM") || d.Contains("STRIP")) return "Esnek kati";
        if (d.Contains("POWDER") || d.Contains("GRANULE") || d.StartsWith("FOR SUSPENSION")
            || d.Contains("FOR SOLUTION") || d.Contains("FOR SUSPENSION")) return "Oral toz";
        if (d.Contains("SUSPENSION") || d.Contains("SOLUTION") || d.Contains("SYRUP") || d.Contains("ELIXIR")
            || d.Contains("LIQUID") || d.Contains("CONCENTRATE") || d.Contains("TINCTURE")) return "Oral sivi";
        if (d.Contains("TABLET") || d.Contains("CAPSULE")) return "Klasik kati";
        return "";
    }

    // ---- step A ----
    public static string IndexNdc(string ndcPath, string outCsv, HashSet<string> wanted)
    {
        var rows = new List<string> { "product_ndc;etken;sekil_grubu;ndc_sekil" };
        int kept = 0, seen = 0;
        var rxNdc = new Regex("\"product_ndc\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var rxForm = new Regex("\"dosage_form\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        var rxRoute = new Regex("\"route\"\\s*:\\s*\\[([^\\]]*)\\]", RegexOptions.Compiled | RegexOptions.Singleline);
        var rxAct = new Regex("\"active_ingredients\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Compiled | RegexOptions.Singleline);
        var rxName = new Regex("\"name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        foreach (string rec in Records(ndcPath))
        {
            seen++;
            var mr = rxRoute.Match(rec);
            if (!mr.Success || !mr.Groups[1].Value.ToUpperInvariant().Contains("ORAL")) continue;
            var mf = rxForm.Match(rec); if (!mf.Success) continue;
            string grp = FormGroup(mf.Groups[1].Value); if (grp == "") continue;
            var ma = rxAct.Match(rec); if (!ma.Success) continue;
            var names = rxName.Matches(ma.Groups[1].Value).Cast<Match>().Select(m => m.Groups[1].Value);
            string key = Norm(string.Join("/", names));
            if (!wanted.Contains(key)) continue;
            var mn = rxNdc.Match(rec); if (!mn.Success) continue;
            rows.Add(mn.Groups[1].Value + ";" + key + ";" + grp + ";" + mf.Groups[1].Value.Replace(';', ','));
            kept++;
        }
        File.WriteAllText(outCsv, string.Join("\r\n", rows), Encoding.UTF8);
        return "NDC kaydi taranan=" + seen + " kohortla eslesen oral urun=" + kept;
    }

    // yields each top-level object inside "results"
    static IEnumerable<string> Records(string path)
    {
        using (var sr = new StreamReader(path))
        {
            int depth = 0; bool inStr = false, esc = false, started = false;
            var sb = new StringBuilder(); var buf = new char[1 << 16]; int n;
            while ((n = sr.Read(buf, 0, buf.Length)) > 0)
                for (int i = 0; i < n; i++)
                {
                    char c = buf[i];
                    if (esc) { esc = false; if (started) sb.Append(c); continue; }
                    if (c == '\\' && inStr) { esc = true; if (started) sb.Append(c); continue; }
                    if (c == '"') inStr = !inStr;
                    if (!inStr)
                    {
                        if (c == '{')
                        {
                            depth++;
                            if (depth == 2 && !started) { started = true; sb.Length = 0; sb.Append(c); continue; }
                        }
                        else if (c == '}')
                        {
                            if (depth == 2 && started) { sb.Append(c); depth--; started = false; yield return sb.ToString(); continue; }
                            depth--;
                        }
                    }
                    if (started) sb.Append(c);
                }
        }
    }

    // ---- excipient dictionary ----
    // Flavouring agents are deliberately absent: they are proprietary and are not UNII-coded in
    // spl_product_data_elements (the string "FLAVOR" occurs in 23 of 19 634 products), so flavour
    // use is not observable in this source and no category may claim to measure it.
    public static readonly string[] CatName = {
        "Intense sweetener", "Polyol", "Sugar", "Preservative",
        "Solvent or surfactant", "Colourant", "Suspending agent" };

    static readonly string[][] Terms = {
        new[]{"ASPARTAME","SUCRALOSE","SACCHARIN","ACESULFAME","NEOTAME","STEVIOL","STEVIA","THAUMATIN","CYCLAMATE"},
        new[]{"SORBITOL","XYLITOL","MALTITOL","ISOMALT","ERYTHRITOL","MANNITOL"},
        new[]{"SUCROSE","FRUCTOSE","DEXTROSE","GLUCOSE","CORN SYRUP","MALTODEXTRIN","HONEY"},
        new[]{"SODIUM BENZOATE","BENZOIC ACID","METHYLPARABEN","PROPYLPARABEN","BUTYLPARABEN",
              "POTASSIUM SORBATE","SORBIC ACID","BENZYL ALCOHOL","BENZALKONIUM","PARABEN"},
        new[]{"PROPYLENE GLYCOL","POLYETHYLENE GLYCOL","MACROGOL","POLYSORBATE","POLOXAMER",
              "SODIUM LAURYL SULFATE","DEHYDRATED ALCOHOL"},
        new[]{"FD&C","D&C","TITANIUM DIOXIDE","FERRIC OXIDE","IRON OXIDE","ALUMINUM LAKE","ALUMINIUM LAKE","CARMINE"},
        new[]{"XANTHAN","CARBOXYMETHYLCELLULOSE","CARMELLOSE","CARRAGEENAN","GUAR","ACACIA","TRAGACANTH","ALGINATE"}
    };

    // A term is ignored when it names the product's own active ingredient, so that e.g. macrogol
    // 3350 (an active in this cohort) is not counted as that product's solvent excipient.
    public static bool[] Classify(string text, string activeKey)
    {
        string t = (text ?? "").ToUpperInvariant();
        string a = " " + (activeKey ?? "").ToUpperInvariant() + " ";
        var r = new bool[Terms.Length];
        for (int c = 0; c < Terms.Length; c++)
            foreach (string w in Terms[c])
            {
                if (!t.Contains(w)) continue;
                bool isActive = true;
                foreach (string piece in w.Split(' '))
                    if (piece.Length > 2 && !a.Contains(" " + piece + " ")) { isActive = false; break; }
                if (!isActive) { r[c] = true; break; }
            }
        return r;
    }

    public static bool AnySweet(bool[] c) { return c[0] || c[1] || c[2]; }   // any sweetening agent
    public static bool Intense(bool[] c) { return c[0]; }                     // unambiguous taste-masking intent

    // ---- step C ----
    public class Prod { public string Ndc, Ing, Grp, Text; public bool[] Cat; }

    public static List<Prod> Join(string ndcCsv, string labelCsv)
    {
        var map = new Dictionary<string, string[]>();
        foreach (var l in File.ReadAllLines(ndcCsv).Skip(1))
        { var a = l.Split(';'); if (a.Length >= 3) map[a[0]] = new[] { a[1], a[2] }; }

        var outp = new List<Prod>(); var seen = new HashSet<string>();
        foreach (var l in File.ReadAllLines(labelCsv).Skip(1))
        {
            var a = l.Split(new[] { ';' }, 2); if (a.Length < 2) continue;
            string[] m; if (!map.TryGetValue(a[0], out m)) continue;
            if (!seen.Add(a[0])) continue;
            outp.Add(new Prod { Ndc = a[0], Ing = m[0], Grp = m[1], Text = a[1], Cat = Classify(a[1], m[0]) });
        }
        return outp;
    }

    static readonly string[] GRP = { "Klasik kati", "Esnek kati", "Oral sivi", "Oral toz" };

    public static string Report(List<Prod> P, string outDir)
    {
        var o = new StringBuilder();
        o.AppendLine("eslesen urun: " + P.Count + ", etken madde: " + P.Select(p => p.Ing).Distinct().Count());

        // 1) excipient prevalence by form group
        var csv = new List<string> { "form;products;" + string.Join(";", CatName) + ";any_sweetener" };
        foreach (string g in GRP)
        {
            var s = P.Where(p => p.Grp == g).ToList(); if (s.Count == 0) continue;
            var cells = new List<string>();
            for (int c = 0; c < CatName.Length; c++) cells.Add((100.0 * s.Count(p => p.Cat[c]) / s.Count).ToString("0.0", IC));
            cells.Add((100.0 * s.Count(AnySweet2) / s.Count).ToString("0.0", IC));
            csv.Add(g + ";" + s.Count + ";" + string.Join(";", cells));
            o.AppendLine(g.PadRight(12) + " n=" + s.Count.ToString().PadLeft(6)
                + "  yogun tatlandirici %" + (100.0 * s.Count(p => Intense(p.Cat)) / s.Count).ToString("0.0", IC).PadLeft(5)
                + "  herhangi tatlandirici %" + (100.0 * s.Count(AnySweet2) / s.Count).ToString("0.0", IC).PadLeft(5));
        }
        File.WriteAllText(Path.Combine(outDir, "yardimci_madde_sekil.csv"), string.Join("\r\n", csv), Encoding.UTF8);

        // 2) ingredient x form profile, used by the stratified analysis
        var prof = new List<string> { "ingredient;form;products;intense_rate;sweet_rate;intense;sweet" };
        foreach (var g in P.GroupBy(p => p.Ing + "|" + p.Grp).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var a = g.Key.Split('|'); int n = g.Count();
            double ri = (double)g.Count(p => Intense(p.Cat)) / n;
            double rs = (double)g.Count(AnySweet2) / n;
            prof.Add(a[0] + ";" + a[1] + ";" + n + ";" + ri.ToString("0.000", IC) + ";" + rs.ToString("0.000", IC)
                     + ";" + (ri >= 0.5 ? "1" : "0") + ";" + (rs >= 0.5 ? "1" : "0"));
        }
        File.WriteAllText(Path.Combine(outDir, "yardimci_madde_profil.csv"), string.Join("\r\n", prof), Encoding.UTF8);
        o.AppendLine("profil satiri: " + (prof.Count - 1));
        return o.ToString();
    }

    static bool AnySweet2(Prod p) { return AnySweet(p.Cat); }

    // ---- step D: does the form effect depend on the excipient profile? ----
    // For each child-oriented form the cohort's ingredients are split by whether that ingredient's
    // products in that form declare an intense sweetener. The same contrast is then estimated in
    // each stratum, with the empirical null held at its full-cohort value, and the two are compared.
    static HybridPilot.Data Pick(HybridPilot.Data D, List<int> idx, List<int> drugOf, int g2)
    {
        var R = new HybridPilot.Data { N = idx.Count, G = g2, Drug = drugOf.ToArray(), X = new byte[HybridPilot.NF][] };
        for (int f = 0; f < HybridPilot.NF; f++) { var a = new byte[idx.Count]; for (int i = 0; i < idx.Count; i++) a[i] = D.X[f][idx[i]]; R.X[f] = a; }
        foreach (var kv in D.Y) { var a = new byte[idx.Count]; for (int i = 0; i < idx.Count; i++) a[i] = kv.Value[idx[i]]; R.Y[kv.Key] = a; }
        return R;
    }
    static string F(double v) { return v.ToString("0.00", IC); }
    static string F3(double v) { return v.ToString("0.000", IC); }
    static double Phi(double z)
    {
        double t = 1 / (1 + 0.2316419 * Math.Abs(z)), d = 0.3989423 * Math.Exp(-z * z / 2);
        double p = d * t * (0.3193815 + t * (-0.3565638 + t * (1.781478 + t * (-1.821256 + t * 1.330274))));
        return z > 0 ? 1 - p : p;
    }

    public static string Strat(string dir, string outDir, string profCsv, double[] w, int trees)
    {
        var DOM = new[] { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" };
        var P = PedFormX.Build(dir, 10, 40, null); var D = P.D;
        var o = new StringBuilder();

        // ingredient key + form -> intense-sweetener flag
        var flag = new Dictionary<string, int>(); var nprod = new Dictionary<string, int>();
        foreach (var l in File.ReadAllLines(profCsv).Skip(1))
        {
            var a = l.Split(';'); if (a.Length < 7) continue;
            flag[a[0] + "|" + a[1]] = int.Parse(a[5]); nprod[a[0] + "|" + a[1]] = int.Parse(a[2]);
        }

        // full-cohort empirical null, held fixed in every stratum
        var nc = new PedFormX.Est[P.NC.Count];
        System.Threading.Tasks.Parallel.For(0, P.NC.Count, k => nc[k] = PedFormX.Learn(D, P.NC[k], trees, 3));
        var nu = new PedFormX.Null[3];
        for (int f = 0; f < 3; f++)
            nu[f] = PedFormX.FitNull(nc.Select(e => PedFormX.Stack(e, w, f)).ToArray(), nc.Select(e => e.Se[f]).ToArray());

        var byDrug = new List<int>[D.G]; for (int g = 0; g < D.G; g++) byDrug[g] = new List<int>();
        for (int i = 0; i < D.N; i++) byDrug[D.Drug[i]].Add(i);

        var csv = new List<string> { "domain;form;stratum;ingredients;cases;form_cases;outcome_in_form;OR;lo;hi;p" };
        var inter = new List<string> { "domain;form;OR_unsweetened;OR_sweetened;ratio;lo;hi;p_interaction" };

        for (int f = 0; f < 3; f++)
        {
            var side = new List<int>[2] { new List<int>(), new List<int>() };
            int miss = 0;
            for (int g = 0; g < D.G; g++)
            {
                string k = Norm(P.DrugName(g)) + "|" + HybridPilot.FN[f];
                int v; if (!flag.TryGetValue(k, out v)) { miss++; continue; }
                side[v].Add(g);
            }
            o.AppendLine(HybridPilot.FN[f] + ": tatlandiricisiz=" + side[0].Count + " ilac, tatlandiricili="
                + side[1].Count + " ilac, urun verisi yok=" + miss);

            var cal = new PedFormX.Cal[2][];
            for (int s = 0; s < 2; s++)
            {
                if (side[s].Count < 5) { cal[s] = null; continue; }
                var idx = new List<int>(); var drugOf = new List<int>();
                for (int j = 0; j < side[s].Count; j++)
                    foreach (int i in byDrug[side[s][j]]) { idx.Add(i); drugOf.Add(j); }
                var Ds = Pick(D, idx, drugOf, side[s].Count);
                int formCases = 0; for (int i = 0; i < Ds.N; i++) if (Ds.X[f][i] == 1) formCases++;
                cal[s] = new PedFormX.Cal[DOM.Length];
                for (int d = 0; d < DOM.Length; d++)
                {
                    var e = PedFormX.Learn(Ds, Ds.Y[DOM[d]], trees, 3);
                    var c = PedFormX.Calibrate(PedFormX.Stack(e, w, f), e.Se[f], nu[f]);
                    cal[s][d] = c;
                    int oc = 0; for (int i = 0; i < Ds.N; i++) if (Ds.X[f][i] == 1 && Ds.Y[DOM[d]][i] == 1) oc++;
                    csv.Add(string.Join(";", new[] { DOM[d], HybridPilot.FN[f], s == 1 ? "sweetened" : "unsweetened",
                        side[s].Count.ToString(), Ds.N.ToString(), formCases.ToString(), oc.ToString(),
                        F(Math.Exp(c.Th)), F(Math.Exp(c.Lo)), F(Math.Exp(c.Hi)), F3(c.P) }));
                }
            }
            if (cal[0] != null && cal[1] != null)
                for (int d = 0; d < DOM.Length; d++)
                {
                    double diff = cal[1][d].Th - cal[0][d].Th;
                    double se = Math.Sqrt(cal[1][d].Se * cal[1][d].Se + cal[0][d].Se * cal[0][d].Se);
                    double p = 2 * (1 - Phi(Math.Abs(diff / se)));
                    inter.Add(string.Join(";", new[] { DOM[d], HybridPilot.FN[f],
                        F(Math.Exp(cal[0][d].Th)), F(Math.Exp(cal[1][d].Th)), F(Math.Exp(diff)),
                        F(Math.Exp(diff - 1.96 * se)), F(Math.Exp(diff + 1.96 * se)), F3(p) }));
                }
        }
        File.WriteAllText(Path.Combine(outDir, "yardimci_madde_katman.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "yardimci_madde_etkilesim.csv"), string.Join("\r\n", inter), Encoding.UTF8);
        o.AppendLine(); o.AppendLine(string.Join("\r\n", inter));
        return o.ToString();
    }
}
