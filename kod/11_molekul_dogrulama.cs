// Molecule layer (FDA data) and external validation (Canada Vigilance). Compile with 03, 08.
// HYPOTHESES, FIXED BEFORE THE FIRST RUN (22 Dec 2026):
//  H1  taste complaints rise more with flexible forms (liquid, powder, chewable) when more drug can dissolve in the mouth:
//      Cdis = min(dose / 5 mL, solubility), following the "taste index" idea of Keating et al. 2020. Outcomes: TAT, OGURME.
//  H2  product defects rise more with flexible forms when the dose cannot dissolve (dose number Do = dose/5 mL/solubility). Outcome: URUN.
//  Exploratory: logP, logS, log dose, experimental bitterness note (HSDB). Negative control: the same tests on KONTROL.
// Solubility is CALCULATED (ESOL, Delaney 2004), not measured; for salts and ionised drugs it is a rough proxy.
// The unit of inference is the DRUG: p-values permute the molecular trait between drugs, intervals resample drugs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

public static class MolLayer
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString("0.00", IC); }
    static readonly Dictionary<string, string> Alias = new Dictionary<string, string> { { "VALPROATE", "VALPROIC ACID" }, { "DIVALPROEX", "VALPROIC ACID" }, { "TRAMETINIB DIMETHYL SULFOXIDE", "TRAMETINIB" }, { "ELTROMBOPAG OLAMINE", "ELTROMBOPAG" },
        { "CYSTEAMINE BITARTRATE", "CYSTEAMINE" }, { "ESCITALOPRAM OXALATE", "ESCITALOPRAM" }, { "OXYBUTYNIN CHLORIDE", "OXYBUTYNIN" }, { "MYCOPHENOLATE", "MYCOPHENOLATE MOFETIL" }, { "CEFUROXIME", "CEFUROXIME AXETIL" }, { "CEFPODOXIME", "CEFPODOXIME PROXETIL" }, { "PHENYLBUTYRATE", "4-PHENYLBUTYRIC ACID" } };

    static List<Dictionary<string, string>> Csv(string f)
    {
        var l = File.ReadAllLines(f); Func<string, string[]> sp = s => Regex.Matches(s, "\"((?:[^\"]|\"\")*)\"|([^;]+)|(?<=;|^)(?=;|$)").Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).ToArray();
        var h = l[0].TrimStart('\uFEFF').Split(';').Select(s => s.Trim('"')).ToArray(); return l.Skip(1).Select(s => { var a = sp(s); var d = new Dictionary<string, string>(); for (int i = 0; i < h.Length; i++) d[h[i]] = i < a.Length ? a[i] : ""; return d; }).ToList();
    }
    static double D(string s) { double v; return double.TryParse(s, NumberStyles.Any, IC, out v) ? v : double.NaN; }

    // traits per FAERS drug name
    public static Dictionary<string, Dictionary<string, double>> Traits(string molDir, Dictionary<string, double> dose, IEnumerable<string> drugs)
    {
        var pc = Csv(Path.Combine(molDir, "pubchem.csv")).ToDictionary(x => x["ad"]);
        // experimental bitter / not-bitter labels confirmed against PubChem CIDs (BitterDB via BitterPredict)
        var bdb = new Dictionary<string, double>(); string bf = Path.Combine(molDir, "acilik_etiket.csv");
        if (File.Exists(bf)) foreach (var x in Csv(bf)) if (x["etiket"] == "aci" || x["etiket"] == "aci degil") bdb[x["ad"]] = x["etiket"] == "aci" ? 1 : 0; var ch = Csv(Path.Combine(molDir, "chembl.csv")).Where(x => x["alogp"] != "").GroupBy(x => x["ad"]).ToDictionary(g => g.Key, g => g.First());
        var r = new Dictionary<string, Dictionary<string, double>>();
        foreach (var g in drugs)
        {
            if (g.Contains("\\")) continue; string n = Alias.ContainsKey(g) ? Alias[g] : g; if (!pc.ContainsKey(n)) continue; var t = new Dictionary<string, double>(); var p = pc[n];
            double logp = D(p["xlogp"]), mw = D(p["mw"]); if (!double.IsNaN(logp)) t["logP"] = logp; if (dose.ContainsKey(g)) t["log doz"] = Math.Log10(dose[g]);
            string b = p["hsdb_tat"].ToLowerInvariant(); double hs = b.Contains("bitter") || b.Contains("acrid") ? 1 : 0;
            if (b != "") t["aci (HSDB)"] = hs;
            if (bdb.ContainsKey(n)) t["aci (BitterDB)"] = bdb[n];
            if (bdb.ContainsKey(n) || b != "") t["aci (birlesik)"] = bdb.ContainsKey(n) ? bdb[n] : hs;
            Dictionary<string, string> c; if (!double.IsNaN(logp) && ch.TryGetValue(n, out c))
            {
                string s = Regex.Replace(c["smiles"], "Cl|Br|Na|Si|Se|Ca|Mg", "X"); double ap = Regex.Matches(s, "[cnosp]").Count / D(c["agir_atom"]);
                double ls = 0.16 - 0.63 * logp - 0.0062 * mw + 0.066 * D(c["rtb"]) - 0.74 * ap; t["log S"] = ls; double mgml = Math.Pow(10, ls) * mw;
                if (dose.ContainsKey(g)) { double conc = dose[g] / 5; t["log Cdis"] = Math.Log10(Math.Min(conc, mgml)); t["log Do"] = Math.Log10(conc / mgml); }
            }
            r[g] = t;
        }
        return r;
    }

    class Cell { public int G; public double[] Z; public double N, Y; public bool Flex; }
    // within-drug logistic regression on aggregated cells; drug intercepts are profiled out; w = drug weights (bootstrap)
    static double[] Fit(List<Cell> c, int G, int K, double[] w, double[] b0)
    {
        var B = new double[K]; var a = (double[])b0.Clone();
        for (int it = 0; it < 14; it++)
        {
            for (int k = 0; k < 3; k++) Icpt(c, G, B, a);
            var sw = new double[G]; var mz = new double[G, K]; var p = new double[c.Count];
            for (int j = 0; j < c.Count; j++) { var x = c[j]; double e = a[x.G]; for (int k = 0; k < K; k++) e += B[k] * x.Z[k]; p[j] = 1 / (1 + Math.Exp(-e)); double v = x.N * p[j] * (1 - p[j]); sw[x.G] += v; for (int k = 0; k < K; k++) mz[x.G, k] += v * x.Z[k]; }
            var A = new double[K, K]; var g = new double[K]; var zc = new double[K];
            for (int j = 0; j < c.Count; j++) { var x = c[j]; double u = w == null ? 1 : w[x.G]; if (u == 0 || sw[x.G] <= 0) continue; double v = u * x.N * p[j] * (1 - p[j]), r = u * (x.Y - x.N * p[j]); for (int k = 0; k < K; k++) zc[k] = x.Z[k] - mz[x.G, k] / sw[x.G]; for (int k = 0; k < K; k++) { g[k] += zc[k] * r; for (int l = 0; l <= k; l++) A[k, l] += v * zc[k] * zc[l]; } }
            double mx = 0; for (int k = 0; k < K; k++) { for (int l = 0; l < k; l++) A[l, k] = A[k, l]; A[k, k] += 0.1; g[k] -= 0.1 * B[k]; }
            var s = Solve(A, g, K); for (int k = 0; k < K; k++) { double q = Math.Max(-1.5, Math.Min(1.5, s[k])); B[k] += q; mx = Math.Max(mx, Math.Abs(q)); } if (mx < 1e-4) break;
        }
        return B;
    }
    static void Icpt(List<Cell> c, int G, double[] B, double[] a)
    {
        var g = new double[G]; var h = new double[G]; foreach (var x in c) { double e = a[x.G]; for (int k = 0; k < B.Length; k++) e += B[k] * x.Z[k]; double p = 1 / (1 + Math.Exp(-e)); g[x.G] += x.Y - x.N * p; h[x.G] += x.N * p * (1 - p); }
        for (int i = 0; i < G; i++) if (h[i] > 0) a[i] += Math.Max(-1.5, Math.Min(1.5, g[i] / (h[i] + 1e-6)));
    }
    static double LL(List<Cell> c, int G, double[] B, double[] a0) { var a = (double[])a0.Clone(); for (int k = 0; k < 15; k++) Icpt(c, G, B, a); double l = 0; foreach (var x in c) { double e = a[x.G]; for (int k = 0; k < B.Length; k++) e += B[k] * x.Z[k]; l += x.Y * e - x.N * Math.Log(1 + Math.Exp(e)); } return l; }
    static double[] Solve(double[,] A, double[] b, int n)
    {
        for (int i = 0; i < n; i++) { int p = i; for (int r = i + 1; r < n; r++) if (Math.Abs(A[r, i]) > Math.Abs(A[p, i])) p = r; if (p != i) { for (int k = 0; k < n; k++) { double t = A[i, k]; A[i, k] = A[p, k]; A[p, k] = t; } double u = b[i]; b[i] = b[p]; b[p] = u; } for (int r = i + 1; r < n; r++) { double f = A[r, i] / A[i, i]; for (int k = i; k < n; k++) A[r, k] -= f * A[i, k]; b[r] -= f * b[i]; } }
        for (int i = n - 1; i >= 0; i--) { for (int k = i + 1; k < n; k++) b[i] -= A[i, k] * b[k]; b[i] /= A[i, i]; } return b;
    }
    // columns: 0-2 form (chewable, liquid, powder), 3 age, 4 age2, 5 consumer, 6 US, 7-8 period, [9 flexible x trait]
    static List<Cell> Cells(List<FaersAnalysis.Case> x, string dom, Dictionary<string, int> id, Dictionary<string, double> z)
    {
        int K = z == null ? 9 : 10;
        return x.GroupBy(q => q.Drug + "|" + q.Form.Replace("Uzatilmis tablet", "Tablet").Replace("Kapsul", "Tablet") + "|" + q.AgeY + "|" + q.Rep + "|" + q.Us + "|" + q.Per).Select(g =>
        {
            var q = g.First(); var v = new double[K]; int f = Array.IndexOf(DrugTable.Flex, q.Form); if (f >= 0) v[f] = 1; double a = (q.AgeY - 6) / 4.0; v[3] = a; v[4] = a * a; v[5] = q.Rep == "Yakin/tuketici" ? 1 : 0; v[6] = q.Us == "ABD" ? 1 : 0; v[7] = q.Per == "2019-22" ? 1 : 0; v[8] = q.Per == "2023-26" ? 1 : 0;
            if (z != null) v[9] = f >= 0 ? z[q.Drug] : 0; return new Cell { G = id[q.Drug], Z = v, N = g.Count(), Y = g.Count(c => c.Y[dom]), Flex = f >= 0 };
        }).ToList();
    }

    public static string Molecule(string dir, string molDir, string outDir, string[] domains, string tag)
    {
        var all = DrugTable.Oral(dir); var dose = DrugTable.DoseMg(dir, all); var tr = Traits(molDir, dose, all.Select(x => x.Drug).Distinct()); var o = new StringBuilder(); var csv = new List<string> { "sorun;ozellik;ilac;vaka;OR_orani_1SS;alt;ust;p_permutasyon;ilac_cikarinca_min;ilac_cikarinca_max;en_etkili_ilac;gorulmemis_ilac_LL_farki;dusuk_ozellikte_OR;yuksek_ozellikte_OR" };
        foreach (var dom in domains) foreach (var t in new[] { "log Cdis", "log Do", "logP", "log S", "log doz", "aci (HSDB)", "aci (BitterDB)", "aci (birlesik)" })
        {
            // informative drugs only: trait known, both kinds of form present, at least one case of the problem
            var x = all.Where(q => tr.ContainsKey(q.Drug) && tr[q.Drug].ContainsKey(t)).GroupBy(q => q.Drug).Where(g => g.Any(q => q.Y[dom])).SelectMany(g => g).ToList();
            var dr = x.Select(q => q.Drug).Distinct().OrderBy(q => q, StringComparer.Ordinal).ToList(); int G = dr.Count, ev = x.Count(q => q.Y[dom]); if (G < 8) { o.AppendLine(dom + " x " + t + ": yalniz " + G + " ilac, denenmedi"); continue; }
            var id = dr.Select((s, i) => new { s, i }).ToDictionary(q => q.s, q => q.i); double m = dr.Average(s => tr[s][t]), sd = t.StartsWith("aci") ? 1 : Math.Sqrt(dr.Average(s => Math.Pow(tr[s][t] - m, 2))); if (sd < 1e-9) continue;
            var z = dr.ToDictionary(s => s, s => (tr[s][t] - m) / sd); var c = Cells(x, dom, id, z); var a0 = new double[G]; for (int i = 0; i < G; i++) { double n = 0, y = 0; foreach (var q in c) if (q.G == i) { n += q.N; y += q.Y; } a0[i] = Math.Log((y + 0.1) / (n - y + 0.1)); }
            var B = Fit(c, G, 10, null, a0);
            // permutation of the trait between drugs: score contributions per drug under the no-interaction model
            var c0 = Cells(x, dom, id, null); var B0 = Fit(c0, G, 9, null, a0); var a = (double[])a0.Clone(); for (int k = 0; k < 15; k++) Icpt(c0, G, B0, a); var U = new double[G]; foreach (var q in c0) if (q.Flex) { double e = a[q.G]; for (int k = 0; k < 9; k++) e += B0[k] * q.Z[k]; U[q.G] += q.Y - q.N / (1 + Math.Exp(-e)); }
            var zz = dr.Select(s => z[s]).ToArray(); double obs = Math.Abs(Enumerable.Range(0, G).Sum(i => zz[i] * U[i])); var rnd = new Random(42); int ge = 0, P = 20000; for (int r = 0; r < P; r++) { for (int i = G - 1; i > 0; i--) { int j = rnd.Next(i + 1); double q = zz[i]; zz[i] = zz[j]; zz[j] = q; } double s = 0; for (int i = 0; i < G; i++) s += zz[i] * U[i]; if (Math.Abs(s) >= obs - 1e-12) ge++; }
            var bs = new double[200]; var seeds = bs.Select(q => rnd.Next()).ToArray(); Parallel.For(0, 200, r => { var rr = new Random(seeds[r]); var w = new double[G]; for (int i = 0; i < G; i++) w[rr.Next(G)]++; bs[r] = Fit(c, G, 10, w, a0)[9]; }); Array.Sort(bs);
            var lo = new double[G]; Parallel.For(0, G, i => { var w = Enumerable.Repeat(1.0, G).ToArray(); w[i] = 0; lo[i] = Fit(c, G, 10, w, a0)[9]; }); int far = Enumerable.Range(0, G).OrderByDescending(i => Math.Abs(lo[i] - B[9])).First();
            // does the trait help for drugs the model has never seen? 10 folds of drugs, 3 repeats
            double gain = 0; var folds = Enumerable.Range(0, 30).ToArray(); var fr = new[] { 1, 2, 3 }.Select(q => { var rr = new Random(q); return Enumerable.Range(0, G).Select(i => rr.Next(10)).ToArray(); }).ToArray(); var gg = new double[30];
            Parallel.ForEach(folds, k => { var f = fr[k / 10]; var w = Enumerable.Range(0, G).Select(i => f[i] == k % 10 ? 0.0 : 1.0).ToArray(); if (w.All(q => q == 1)) return; var b1 = Fit(c, G, 10, w, a0); var b2 = Fit(c0, G, 9, w, a0); gg[k] = LL(c.Where(q => w[q.G] == 0).ToList(), G, b1, a0) - LL(c0.Where(q => w[q.G] == 0).ToList(), G, b2, a0); }); gain = gg.Sum() / 3;
            // average flexible-form effect at trait -1 SD and +1 SD
            double fl = 0, nn = 0; foreach (var q in c) for (int k = 0; k < 3; k++) if (q.Z[k] == 1) { fl += B[k] * q.N; nn += q.N; } fl /= nn;
            double pv = (ge + 1.0) / (P + 1);
            o.AppendLine(dom + " x " + t + ": ilac " + G + ", vaka " + ev + " | OR orani/1SS " + F(Math.Exp(B[9])) + " (" + F(Math.Exp(bs[5])) + "-" + F(Math.Exp(bs[194])) + ") p=" + pv.ToString("0.000", IC) + " | biri cikinca " + F(Math.Exp(lo.Min())) + "-" + F(Math.Exp(lo.Max())) + " [" + dr[far] + "] | yeni ilacta LL farki " + gain.ToString("+0.0;-0.0", IC) + " | sekil OR dusuk/yuksek " + F(Math.Exp(fl - B[9])) + "/" + F(Math.Exp(fl + B[9])));
            csv.Add(string.Join(";", new[] { dom, t, G.ToString(), ev.ToString(), F(Math.Exp(B[9])), F(Math.Exp(bs[5])), F(Math.Exp(bs[194])), pv.ToString("0.0000", IC), F(Math.Exp(lo.Min())), F(Math.Exp(lo.Max())), dr[far], gain.ToString("0.00", IC), F(Math.Exp(fl - B[9])), F(Math.Exp(fl + B[9])) }));
        }
        File.WriteAllLines(Path.Combine(outDir, "molekul_" + tag + ".csv"), csv, new UTF8Encoding(true)); return o.ToString();
    }

    // ---- external validation: the same within-drug contrasts in FDA data WITHOUT Canadian cases and in Canada Vigilance ----
    public static HashSet<string> Country(string dir, string cc) { return new HashSet<string>(File.ReadLines(Path.Combine(dir, "vaka.tsv")).Select(l => l.Split('\t')).Where(a => a[7] == cc).Select(a => a[0])); }
    public static string Validate(string fda, string can, string outDir)
    {
        var o = new StringBuilder(); var drop = Country(fda, "CA"); var lc = new StringBuilder();
        var A = FaersAnalysis.Load(fda, new StringBuilder(), new Dictionary<string, int>()).Where(c => !drop.Contains(c.Id)).ToList(); var C = FaersAnalysis.Load(can, lc, new Dictionary<string, int>()); o.AppendLine("KANADA\n" + lc);
        o.AppendLine("Kanada sekil: " + string.Join(", ", C.GroupBy(c => c.Form).OrderByDescending(g => g.Count()).Select(g => g.Key + "=" + g.Count()))); o.AppendLine("Kanada sorun: " + string.Join(", ", FaersAnalysis.Domains.Keys.Select(d => d + "=" + C.Count(c => c.Y[d]))));
        var csv = new List<string> { "karsilastirma;sorun;fda_x;fda_ref;fda_OR;fda_alt;fda_ust;kanada_x;kanada_xN;kanada_ref;kanada_refN;kanada_ilac;kanada_OR;kanada_alt;kanada_ust;kanada_ham_OR" };
        foreach (var f in new[] { new[] { "Esnek kati" }, new[] { "Oral sivi" }, new[] { "Oral toz" }, DrugTable.Flex }) foreach (var d in new[] { "TAT", "OGURME", "HAZIRLAMA", "UYGULAMA", "DOZ", "URUN", "KONTROL" })
        {
            Func<List<FaersAnalysis.Case>, List<FaersAnalysis.Case>> sub = s => { var q = s.Where(c => f.Contains(c.Form) || DrugTable.Solid.Contains(c.Form)).ToList(); var ok = new HashSet<string>(q.GroupBy(c => c.Drug).Where(g => g.Any(c => f.Contains(c.Form)) && g.Any(c => !f.Contains(c.Form))).Select(g => g.Key)); return q.Where(c => ok.Contains(c.Drug)).ToList(); };
            var sa = sub(A); var sc = sub(C); Func<FaersAnalysis.Case, bool> ex = c => f.Contains(c.Form); var e1 = FaersAnalysis.MH(sa, ex, d, c => c.Drug + "|" + c.S); var e2 = FaersAnalysis.MH(sc, ex, d, c => c.Drug + "|" + c.AgeG + "|" + c.Rep); var e3 = FaersAnalysis.MH(C.Where(c => f.Contains(c.Form) || DrugTable.Solid.Contains(c.Form)), ex, d, c => "");
            string n = f.Length > 1 ? "Tum esnek sekiller" : f[0];
            o.AppendLine(n + " " + d + ": FDA " + F(e1.Or) + " (" + F(e1.Lo) + "-" + F(e1.Hi) + ") | KANADA " + e2.A + "/" + e2.N1 + " karsi " + e2.C + "/" + e2.N0 + " OR " + F(e2.Or) + " (" + F(e2.Lo) + "-" + F(e2.Hi) + ") ham " + F(e3.Or));
            csv.Add(string.Join(";", new[] { n, d, e1.A.ToString(), e1.C.ToString(), F(e1.Or), F(e1.Lo), F(e1.Hi), e2.A.ToString(), e2.N1.ToString(), e2.C.ToString(), e2.N0.ToString(), sc.Select(c => c.Drug).Distinct().Count().ToString(), F(e2.Or), F(e2.Lo), F(e2.Hi), F(e3.Or) }));
        }
        File.WriteAllLines(Path.Combine(outDir, "kanada_dogrulama.csv"), csv, new UTF8Encoding(true)); return o.ToString();
    }

    // ---- can the molecule test find an effect at all? simulated outcomes with a KNOWN interaction ----
    // slopeSd = drug-to-drug variation of the form effect that the trait does not explain
    public static string Power(string dir, string molDir, string dom, string t, double[] ratios, double slopeSd, int reps)
    {
        var all = DrugTable.Oral(dir); var dose = DrugTable.DoseMg(dir, all); var tr = Traits(molDir, dose, all.Select(q => q.Drug).Distinct()); var x = all.Where(q => tr.ContainsKey(q.Drug) && tr[q.Drug].ContainsKey(t)).ToList();
        var dr = x.Select(q => q.Drug).Distinct().OrderBy(q => q, StringComparer.Ordinal).ToList(); int G = dr.Count; var id = dr.Select((s, i) => new { s, i }).ToDictionary(q => q.s, q => q.i); double m = dr.Average(s => tr[s][t]), sd = Math.Sqrt(dr.Average(s => Math.Pow(tr[s][t] - m, 2))); var z = dr.ToDictionary(s => s, s => (tr[s][t] - m) / sd);
        var c0 = Cells(x, dom, id, null); var c1 = Cells(x, dom, id, z); double tot = c0.Sum(q => q.N), ev = c0.Sum(q => q.Y); var a0 = new double[G]; for (int i = 0; i < G; i++) { double n = c0.Where(q => q.G == i).Sum(q => q.N), y = c0.Where(q => q.G == i).Sum(q => q.Y); a0[i] = Math.Log((y + 5 * ev / tot) / (n + 5 - y - 5 * ev / tot)); }
        var B0 = Fit(c0, G, 9, null, a0); double fl = 0, nn = 0; foreach (var q in c0) for (int k = 0; k < 3; k++) if (q.Z[k] == 1) { fl += B0[k] * q.N; nn += q.N; } fl /= nn; var o = new StringBuilder(dom + " x " + t + " (" + G + " ilac, " + ev + " vaka, ilaclar arasi ek degiskenlik SS " + F(slopeSd) + "): ");
        foreach (double ratio in ratios)
        {
            var est = new double[reps]; var pv = new double[reps]; var evs = new double[reps];
            Parallel.For(0, reps, r =>
            {
                var rnd = new Random(900 + r); var u = Enumerable.Range(0, G).Select(i => slopeSd * Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble())).ToArray(); var Y = new double[c1.Count]; var by = new double[G];
                for (int j = 0; j < c1.Count; j++) { var q = c1[j]; double e = a0[q.G] - 0.5 * fl; for (int k = 0; k < 9; k++) e += B0[k] * q.Z[k]; if (q.Flex) e += u[q.G] + Math.Log(ratio) * q.Z[9]; double p = 1 / (1 + Math.Exp(-e)); for (int n = 0; n < q.N; n++) if (rnd.NextDouble() < p) Y[j]++; by[q.G] += Y[j]; }
                var keep = Enumerable.Range(0, G).Where(i => by[i] > 0).ToArray(); var map = new int[G]; for (int i = 0; i < G; i++) map[i] = -1; for (int i = 0; i < keep.Length; i++) map[keep[i]] = i; int H = keep.Length; evs[r] = Y.Sum();
                var s1 = new List<Cell>(); var s0 = new List<Cell>(); for (int j = 0; j < c1.Count; j++) if (map[c1[j].G] >= 0) { s1.Add(new Cell { G = map[c1[j].G], Z = c1[j].Z, N = c1[j].N, Y = Y[j], Flex = c1[j].Flex }); s0.Add(new Cell { G = map[c1[j].G], Z = c1[j].Z.Take(9).ToArray(), N = c1[j].N, Y = Y[j], Flex = c1[j].Flex }); }
                var a = keep.Select(i => a0[i]).ToArray(); est[r] = Fit(s1, H, 10, null, a)[9]; var b = Fit(s0, H, 9, null, a); for (int k = 0; k < 15; k++) Icpt(s0, H, b, a); var U = new double[H]; foreach (var q in s0) if (q.Flex) { double e = a[q.G]; for (int k = 0; k < 9; k++) e += b[k] * q.Z[k]; U[q.G] += q.Y - q.N / (1 + Math.Exp(-e)); }
                var zz = keep.Select(i => z[dr[i]]).ToArray(); double mz = zz.Average(); for (int i = 0; i < H; i++) zz[i] -= mz; double obs = Math.Abs(Enumerable.Range(0, H).Sum(i => zz[i] * U[i])); int ge = 0; for (int w = 0; w < 1000; w++) { for (int i = H - 1; i > 0; i--) { int j = rnd.Next(i + 1); double q = zz[i]; zz[i] = zz[j]; zz[j] = q; } double s = 0; for (int i = 0; i < H; i++) s += zz[i] * U[i]; if (Math.Abs(s) >= obs) ge++; } pv[r] = (ge + 1.0) / 1001;
            });
            o.Append("gercek " + F(ratio) + " -> bulunan " + F(Math.Exp(est.OrderBy(q => q).ElementAt(reps / 2))) + ", p<0.05 %" + (100.0 * pv.Count(q => q < 0.05) / reps).ToString("0", IC) + "; ");
        }
        return o.ToString();
    }

    // ---- what drives the Canadian results? per drug, and after collapsing same-day batches ----
    public static string Drivers(string can, string[][] q)
    {
        var C = FaersAnalysis.Load(can, new StringBuilder(), new Dictionary<string, int>()); var o = new StringBuilder();
        foreach (var p in q)
        {
            var f = p[0] == "*" ? DrugTable.Flex : new[] { p[0] }; string d = p[1]; Func<FaersAnalysis.Case, bool> ex = c => f.Contains(c.Form); Func<FaersAnalysis.Case, string> st = c => c.Drug + "|" + c.AgeG + "|" + c.Rep; var s = C.Where(c => ex(c) || DrugTable.Solid.Contains(c.Form)).ToList();
            var ok = new HashSet<string>(s.GroupBy(c => c.Drug).Where(g => g.Any(ex) && g.Any(c => !ex(c))).Select(g => g.Key)); s = s.Where(c => ok.Contains(c.Drug)).ToList(); var b = s.GroupBy(c => c.Drug + "|" + c.Form + "|" + c.Day + "|" + c.Rep + "|" + c.Y[d]).Select(g => g.First()).ToList();
            var e = FaersAnalysis.MH(s, ex, d, st); var e2 = FaersAnalysis.MH(b, ex, d, st); var e3 = FaersAnalysis.MH(s, ex, d, c => c.Drug); o.AppendLine(string.Join("+", f) + " " + d + ": asil " + F(e.Or) + " (" + F(e.Lo) + "-" + F(e.Hi) + "); ayni gun yigini tek sayilinca " + e2.A + " karsi " + e2.C + " OR " + F(e2.Or) + " (" + F(e2.Lo) + "-" + F(e2.Hi) + "); yalniz ilaca gore " + F(e3.Or) + " (" + F(e3.Lo) + "-" + F(e3.Hi) + ")");
            var g2 = s.GroupBy(c => c.Drug).Where(g => g.Any(c => c.Y[d])).OrderByDescending(g => g.Count(c => c.Y[d])).ToList(); o.AppendLine("   ilaclar: " + string.Join("; ", g2.Take(9).Select(g => g.Key + " " + g.Count(c => ex(c) && c.Y[d]) + "/" + g.Count(ex) + " karsi " + g.Count(c => !ex(c) && c.Y[d]) + "/" + g.Count(c => !ex(c))))); if (g2.Count > 0) o.AppendLine("   en etkili ilac cikinca: " + string.Join("; ", g2.Take(3).Select(g => { var w = FaersAnalysis.MH(s.Where(c => c.Drug != g.Key), ex, d, st); return g.Key + " -> " + F(w.Or) + " (" + F(w.Lo) + "-" + F(w.Hi) + ")"; })));
        }
        return o.ToString();
    }
}