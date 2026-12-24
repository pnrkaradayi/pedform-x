// PILOT of the proposed hybrid method (compile with 03_analiz.cs).
// Learners (all predict a log-odds score):
//   NAIVE    gradient boosting without drug information
//   NAIVE+D  gradient boosting with a target-encoded drug feature (what most FAERS+SHAP papers do)
//   L1 MH    design-based within-drug constant effect
//   L2 FE-LR within-drug (drug-intercept) logistic regression with form x child interactions
//   L3 FE-GB within-drug gradient boosting: drug intercepts are re-estimated after every tree
//   STACK    convex combination of L1-L3; weights chosen on HELD-OUT DRUGS with a negative-control penalty
//   STACK-NC STACK minus the form effect found on negative-control outcomes
// Explanation: contrastive effect D_F(x) = score(child x, form F) - score(same child x, classic tablet/capsule)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

public static class HybridPilot
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString("0.00", IC); }
    public const int NF = 8; // 0 flex 1 liquid 2 powder 3 age 4 sex 5 consumer 6 US 7 year
    public static readonly string[] FN = { "Esnek kati", "Oral sivi", "Oral toz" };

    public class Data { public int N, G; public int[] Drug; public byte[][] X; public Dictionary<string, byte[]> Y = new Dictionary<string, byte[]>(); }
    public class Tree { public int[] Feat = new int[7]; public int[] Thr = new int[7]; public double[] Leaf = new double[8]; }
    public class Model
    {
        public List<Tree> T; public double[] B; public double[] MH, SE; public byte[] DrugBin; // one of the parts is filled
        public double Score(byte[][] X, int i, int form, int drug) // form: -1 = as observed, 0 = classic, 1..3 = F
        {
            return Score(f => f == 8 ? DrugBin[drug] : f < 3 && form >= 0 ? (form == f + 1 ? 1 : 0) : X[f][i]);
        }
        public double Score(Func<int, int> x)
        {
            if (MH != null) { double s = 0; for (int f = 0; f < 3; f++) if (x(f) == 1) s += MH[f]; return s; }
            if (B != null) { var z = Expand(x); double s = 0; for (int k = 0; k < z.Length; k++) s += B[k] * z[k]; return s; }
            double r = 0;
            foreach (var t in T) { int n = 0; for (int d = 0; d < 3; d++) n = 2 * n + (x(t.Feat[n]) <= t.Thr[n] ? 1 : 2); r += t.Leaf[n - 7]; }
            return r;
        }
    }
    static double[] Expand(Func<int, int> x)
    {
        double age = (x(3) - 6) / 4.0, con = x(5) - 0.4, us = x(6) - 0.6, yr = (x(7) - 6) / 4.0;
        var z = new double[17]; for (int f = 0; f < 3; f++) z[f] = x(f);
        z[3] = age; z[4] = age * age; z[5] = con; z[6] = us; z[7] = yr;
        for (int f = 0; f < 3; f++) { z[8 + 3 * f] = x(f) * age; z[9 + 3 * f] = x(f) * con; z[10 + 3 * f] = x(f) * us; }
        return z;
    }

    // ---- gradient boosting, depth 3, optional drug intercepts, optional target-encoded drug feature ----
    public static Model Boost(Data D, byte[] y, int[] idx, bool fe, bool drugFeat, int trees)
    {
        int nf = drugFeat ? 9 : NF; var m = new Model { T = new List<Tree>() }; int n = idx.Length;
        double p0 = Math.Max(1e-5, idx.Average(i => (double)y[i])), b0 = Math.Log(p0 / (1 - p0));
        var s = new double[n]; var b = new double[D.G]; for (int g = 0; g < D.G; g++) b[g] = b0;
        if (drugFeat)
        {
            var c = new double[D.G]; var k = new double[D.G]; foreach (int i in idx) { c[D.Drug[i]]++; k[D.Drug[i]] += y[i]; }
            var rate = new double[D.G]; for (int g = 0; g < D.G; g++) rate[g] = (k[g] + 20 * p0) / (c[g] + 20);
            var cut = rate.OrderBy(v => v).ToArray(); m.DrugBin = new byte[D.G];
            for (int g = 0; g < D.G; g++) m.DrugBin[g] = (byte)Math.Min(31, 32 * Array.BinarySearch(cut, rate[g]).Clamp0() / D.G);
        }
        var gr = new double[n]; var he = new double[n]; var node = new int[n];
        for (int t = 0; t < trees; t++)
        {
            if (fe) Intercepts(D, y, idx, s, b, 2);
            for (int j = 0; j < n; j++) { double p = 1 / (1 + Math.Exp(-(s[j] + b[D.Drug[idx[j]]]))); gr[j] = y[idx[j]] - p; he[j] = Math.Max(1e-6, p * (1 - p)); node[j] = 0; }
            var tr = new Tree();
            for (int depth = 0; depth < 3; depth++)
            {
                int first = (1 << depth) - 1, cnt = 1 << depth;
                var hg = new double[cnt, nf, 32]; var hh = new double[cnt, nf, 32];
                for (int j = 0; j < n; j++) { int q = node[j] - first, i = idx[j]; for (int f = 0; f < nf; f++) { int v = f == 8 ? m.DrugBin[D.Drug[i]] : D.X[f][i]; hg[q, f, v] += gr[j]; hh[q, f, v] += he[j]; } }
                for (int q = 0; q < cnt; q++)
                {
                    double GT = 0, HT = 0; for (int v = 0; v < 32; v++) { GT += hg[q, 0, v]; HT += hh[q, 0, v]; }
                    double best = 1e-9; int bf = 0, bt = 31;
                    for (int f = 0; f < nf; f++) { double gl = 0, hl = 0; for (int v = 0; v < 31; v++) { gl += hg[q, f, v]; hl += hh[q, f, v]; double hr = HT - hl, g2 = GT - gl; if (hl < 1 || hr < 1) continue; double gain = gl * gl / (hl + 1) + g2 * g2 / (hr + 1) - GT * GT / (HT + 1); if (gain > best) { best = gain; bf = f; bt = v; } } }
                    tr.Feat[first + q] = bf; tr.Thr[first + q] = bt;
                }
                for (int j = 0; j < n; j++) { int k = node[j], i = idx[j], f = tr.Feat[k]; int v = f == 8 ? m.DrugBin[D.Drug[i]] : D.X[f][i]; node[j] = 2 * k + (v <= tr.Thr[k] ? 1 : 2); }
            }
            var lg = new double[8]; var lh = new double[8]; for (int j = 0; j < n; j++) { lg[node[j] - 7] += gr[j]; lh[node[j] - 7] += he[j]; }
            for (int k = 0; k < 8; k++) tr.Leaf[k] = 0.1 * lg[k] / (lh[k] + 1);
            for (int j = 0; j < n; j++) s[j] += tr.Leaf[node[j] - 7];
            if (!fe) { double a = 0, h = 0; for (int j = 0; j < n; j++) { double p = 1 / (1 + Math.Exp(-(s[j] + b[0]))); a += y[idx[j]] - p; h += p * (1 - p); } double nb = b[0] + a / h; for (int g = 0; g < D.G; g++) b[g] = nb; }
            m.T.Add(tr);
        }
        return m;
    }
    static int Clamp0(this int v) { return v < 0 ? 0 : v; }

    public static void Intercepts(Data D, byte[] y, int[] idx, double[] s, double[] b, int it)
    {
        for (int r = 0; r < it; r++)
        {
            var a = new double[D.G]; var h = new double[D.G]; double mean = 0; int gs = 0;
            for (int j = 0; j < idx.Length; j++) { int g = D.Drug[idx[j]]; double p = 1 / (1 + Math.Exp(-(s[j] + b[g]))); a[g] += y[idx[j]] - p; h[g] += p * (1 - p); }
            for (int g = 0; g < D.G; g++) if (h[g] > 0) { mean += b[g]; gs++; } mean /= Math.Max(1, gs);
            for (int g = 0; g < D.G; g++) if (h[g] > 0) { double st = (a[g] - 0.1 * (b[g] - mean)) / (h[g] + 0.1); b[g] += Math.Max(-1.5, Math.Min(1.5, st)); }
        }
    }

    // ---- within-drug logistic regression with interactions ----
    public static Model FeLogit(Data D, byte[] y, int[] idx)
    {
        int n = idx.Length, K = 17; var Z = new double[n][]; for (int j = 0; j < n; j++) { int i = idx[j]; Z[j] = Expand(f => D.X[f][i]); }
        var B = new double[K]; var s = new double[n]; double p0 = Math.Max(1e-5, idx.Average(i => (double)y[i])); var b = Enumerable.Repeat(Math.Log(p0 / (1 - p0)), D.G).ToArray();
        for (int it = 0; it < 12; it++)
        {
            Intercepts(D, y, idx, s, b, 3);
            // partial out drug means (weighted) so that B uses only within-drug variation
            var w = new double[n]; var r = new double[n]; var sw = new double[D.G]; var mz = new double[D.G][]; for (int g = 0; g < D.G; g++) mz[g] = new double[K];
            for (int j = 0; j < n; j++) { int g = D.Drug[idx[j]]; double p = 1 / (1 + Math.Exp(-(s[j] + b[g]))); w[j] = Math.Max(1e-7, p * (1 - p)); r[j] = y[idx[j]] - p; sw[g] += w[j]; for (int k = 0; k < K; k++) mz[g][k] += w[j] * Z[j][k]; }
            var A = new double[K, K]; var c = new double[K];
            for (int j = 0; j < n; j++) { int g = D.Drug[idx[j]]; for (int k = 0; k < K; k++) { double zk = Z[j][k] - mz[g][k] / sw[g]; c[k] += zk * r[j]; for (int l = k; l < K; l++) A[k, l] += w[j] * zk * (Z[j][l] - mz[g][l] / sw[g]); } }
            for (int k = 0; k < K; k++) { double pen = k < 3 ? 0.5 : k < 8 ? 0.5 : 4; for (int l = 0; l < k; l++) A[k, l] = A[l, k]; A[k, k] += pen; c[k] -= pen * B[k]; }
            var st = Solve(A, c, K); for (int k = 0; k < K; k++) B[k] += Math.Max(-1, Math.Min(1, st[k]));
            for (int j = 0; j < n; j++) { double q = 0; for (int k = 0; k < K; k++) q += B[k] * Z[j][k]; s[j] = q; }
        }
        return new Model { B = B };
    }
    static double[] Solve(double[,] A0, double[] b0, int n)
    {
        var A = (double[,])A0.Clone(); var b = (double[])b0.Clone();
        for (int i = 0; i < n; i++)
        {
            int p = i; for (int r = i + 1; r < n; r++) if (Math.Abs(A[r, i]) > Math.Abs(A[p, i])) p = r;
            if (p != i) { for (int c = 0; c < n; c++) { double t = A[i, c]; A[i, c] = A[p, c]; A[p, c] = t; } double u = b[i]; b[i] = b[p]; b[p] = u; }
            for (int r = i + 1; r < n; r++) { double f = A[r, i] / A[i, i]; if (f == 0) continue; for (int c = i; c < n; c++) A[r, c] -= f * A[i, c]; b[r] -= f * b[i]; }
        }
        for (int i = n - 1; i >= 0; i--) { for (int c = i + 1; c < n; c++) b[i] -= A[i, c] * b[c]; b[i] /= A[i, i]; }
        return b;
    }

    // ---- design-based learner: Mantel-Haenszel within drug x age group x reporter x region ----
    public static Model Mh(Data D, byte[] y, int[] idx)
    {
        var res = new double[3]; var se = new double[3];
        for (int f = 0; f < 3; f++)
        {
            var t = new Dictionary<int, double[]>();
            foreach (int i in idx)
            {
                bool cl = D.X[0][i] + D.X[1][i] + D.X[2][i] == 0; if (!cl && D.X[f][i] == 0) continue;
                int a = D.X[3][i], key = ((D.Drug[i] * 3 + (a < 2 ? 0 : a < 6 ? 1 : 2)) * 2 + D.X[5][i]) * 2 + D.X[6][i];
                double[] v; if (!t.TryGetValue(key, out v)) t[key] = v = new double[4]; v[(cl ? 2 : 0) + (y[i] == 1 ? 0 : 1)]++;
            }
            double R = 0.25, S = 0.25, PR = 0, M = 0, QS = 0; foreach (var v in t.Values) { double n = v.Sum(), r = v[0] * v[3] / n, s = v[1] * v[2] / n, p = (v[0] + v[3]) / n, q = 1 - p; R += r; S += s; PR += p * r; M += p * s + q * r; QS += q * s; }
            res[f] = Math.Log(R / S); se[f] = Math.Sqrt(PR / (2 * R * R) + M / (2 * R * S) + QS / (2 * S * S));
        }
        return new Model { MH = res, SE = se };
    }

    public static double Crude(Data D, byte[] y, int f)
    {
        double a = .5, b = .5, c = .5, d = .5; for (int i = 0; i < D.N; i++) { bool cl = D.X[0][i] + D.X[1][i] + D.X[2][i] == 0; if (cl) { if (y[i] == 1) c++; else d++; } else if (D.X[f][i] == 1) { if (y[i] == 1) a++; else b++; } }
        return Math.Log(a * d / (b * c));
    }
    public static double Contrast(Data D, Model m, int f, int step) // average D_F(x) over children who received form F
    {
        double s = 0; int n = 0, c = 0; for (int i = 0; i < D.N; i++) if (D.X[f][i] == 1 && c++ % step == 0) { s += m.Score(D.X, i, f + 1, D.Drug[i]) - m.Score(D.X, i, 0, D.Drug[i]); n++; }
        return s / n;
    }
    // conditional (within-drug) log-likelihood gain over "no information" on test rows, with drug intercepts profiled out
    public static double LogLik(Data D, byte[] y, int[] idx, double[] s)
    {
        var b = Enumerable.Repeat(-4.0, D.G).ToArray(); Intercepts(D, y, idx, s, b, 12); double l = 0;
        for (int j = 0; j < idx.Length; j++) { double z = s[j] + b[D.Drug[idx[j]]]; l += y[idx[j]] == 1 ? -Math.Log(1 + Math.Exp(-z)) : -Math.Log(1 + Math.Exp(z)); }
        return l;
    }
    public static double Auc(Data D, byte[] y, int[] idx, double[] s) // case versus non-case concordance inside the same drug
    {
        double num = 0, den = 0;
        foreach (var g in Enumerable.Range(0, idx.Length).GroupBy(j => D.Drug[idx[j]]))
        {
            var pos = g.Where(j => y[idx[j]] == 1).Select(j => s[j]).ToArray(); var neg = g.Where(j => y[idx[j]] == 0).Select(j => s[j]).OrderBy(v => v).ToArray();
            if (pos.Length == 0 || neg.Length == 0) continue; double q = 0;
            foreach (double v in pos) { int lo = Lower(neg, v - 1e-9), hi = Lower(neg, v + 1e-9); q += (lo + 0.5 * (hi - lo)) / neg.Length; }
            num += q; den += pos.Length;
        }
        return num / den;
    }
    static int Lower(double[] a, double v) { int l = 0, h = a.Length; while (l < h) { int m = (l + h) / 2; if (a[m] < v) l = m + 1; else h = m; } return l; }

    // evidence-weighted correction: subtract the negative-control effect only as far as it exceeds its own noise
    static double Shrink(double b, double se) { return b == 0 ? 0 : b * Math.Max(0, 1 - se * se / (b * b)); }

    class Fit { public double[] W; public Model[] L; public double[] AucL; public double AucS, AucN; }
    static Fit Hybrid(Data D, byte[] y, int[] fold, double[][] ncBias, double lambda, bool naive)
    {
        int K = 5; var oof = new double[4][]; for (int l = 0; l < 4; l++) oof[l] = new double[D.N];
        Parallel.For(0, K, k =>
        {
            var tr = Enumerable.Range(0, D.N).Where(i => fold[D.Drug[i]] != k).ToArray(); var te = Enumerable.Range(0, D.N).Where(i => fold[D.Drug[i]] == k).ToArray();
            var ms = new[] { Mh(D, y, tr), FeLogit(D, y, tr), Boost(D, y, tr, true, false, 80), naive ? Boost(D, y, tr, false, false, 80) : null };
            for (int l = 0; l < 4; l++) if (ms[l] != null) foreach (int i in te) oof[l][i] = ms[l].Score(D.X, i, -1, D.Drug[i]);
        });
        var all = Enumerable.Range(0, D.N).ToArray(); double best = double.NegativeInfinity; double[] bw = null; var grid = new List<double[]>();
        for (int a = 0; a <= 5; a++) for (int b = 0; a + b <= 5; b++) grid.Add(new[] { a / 5.0, b / 5.0, (5 - a - b) / 5.0 });
        var val = new double[grid.Count];
        Parallel.For(0, grid.Count, g =>
        {
            var w = grid[g]; var s = new double[D.N]; for (int i = 0; i < D.N; i++) s[i] = w[0] * oof[0][i] + w[1] * oof[1][i] + w[2] * oof[2][i];
            double pen = 0; if (ncBias != null) for (int f = 0; f < 3; f++) { double q = 0; for (int l = 0; l < 3; l++) q += w[l] * ncBias[l][f]; pen += q * q; }
            val[g] = LogLik(D, y, all, s) - lambda * pen;
        });
        for (int g = 0; g < grid.Count; g++) if (val[g] > best) { best = val[g]; bw = grid[g]; }
        var r = new Fit { W = bw, L = new[] { Mh(D, y, all), FeLogit(D, y, all), Boost(D, y, all, true, false, 80) } };
        r.AucL = Enumerable.Range(0, 3).Select(l => Auc(D, y, all, oof[l])).ToArray(); if (naive) r.AucN = Auc(D, y, all, oof[3]);
        var st = new double[D.N]; for (int i = 0; i < D.N; i++) st[i] = bw[0] * oof[0][i] + bw[1] * oof[1][i] + bw[2] * oof[2][i];
        r.AucS = Auc(D, y, all, st); return r;
    }
    static double StackC(Data D, Fit h, int f, int step) { double s = 0; for (int l = 0; l < 3; l++) if (h.W[l] > 0) s += h.W[l] * Contrast(D, h.L[l], f, step); return s; }

    public static Data Build(string dir, HashSet<string> drop = null, int min = 10)
    {
        var all = FaersAnalysis.Load(dir, new StringBuilder(), new Dictionary<string, int>()); var solid = new[] { "Tablet", "Uzatilmis tablet", "Kapsul" };
        var c = all.Where(x => (drop == null || !drop.Contains(x.Id)) && (solid.Contains(x.Form) || FN.Contains(x.Form))).ToList();
        var ok = new HashSet<string>(c.GroupBy(x => x.Drug).Where(g => g.Any(x => solid.Contains(x.Form)) && g.Any(x => FN.Contains(x.Form)) && g.Count() >= min).Select(g => g.Key));
        c = c.Where(x => ok.Contains(x.Drug)).ToList(); var id = ok.OrderBy(x => x, StringComparer.Ordinal).Select((x, i) => new { x, i }).ToDictionary(q => q.x, q => q.i);
        var D = new Data { N = c.Count, G = id.Count, Drug = c.Select(x => id[x.Drug]).ToArray(), X = new byte[NF][] };
        for (int f = 0; f < 3; f++) { string n = FN[f]; D.X[f] = c.Select(x => (byte)(x.Form == n ? 1 : 0)).ToArray(); }
        D.X[3] = c.Select(x => (byte)x.AgeY).ToArray(); D.X[4] = c.Select(x => (byte)(x.Sex == "F" ? 1 : x.Sex == "M" ? 2 : 0)).ToArray();
        D.X[5] = c.Select(x => (byte)(x.Rep == "Yakin/tuketici" ? 1 : 0)).ToArray(); D.X[6] = c.Select(x => (byte)(x.Us == "ABD" ? 1 : 0)).ToArray();
        D.X[7] = c.Select(x => (byte)Math.Max(0, int.Parse(x.Day.Substring(0, 4)) - 2014)).ToArray(); // a few latest versions carry an earlier FDA date
        foreach (var d in FaersAnalysis.Domains.Keys) { string q = d; D.Y[q] = c.Select(x => (byte)(x.Y[q] ? 1 : 0)).ToArray(); }
        return D;
    }

    public static string Real(string dir, string outDir)
    {
        var D = Build(dir); var o = new StringBuilder(); var all = Enumerable.Range(0, D.N).ToArray(); var rnd = new Random(7); var fold = Enumerable.Range(0, D.G).Select(g => rnd.Next(5)).ToArray();
        o.AppendLine("GERCEK VERI: vaka=" + D.N + " ilac=" + D.G);
        var nc = Hybrid(D, D.Y["KONTROL"], fold, null, 0, false); var bias = nc.L.Select(m => Enumerable.Range(0, 3).Select(f => Contrast(D, m, f, 3)).ToArray()).ToArray();
        var SEN = nc.L[0].SE; o.AppendLine("kontrol hastaliklarinda bulunan sahte sekil etkisi (OR): " + string.Join(" | ", new[] { "MH", "FE-LR", "FE-GB" }.Select((n, l) => n + " " + string.Join("/", bias[l].Select(b => F(Math.Exp(b)))))));
        var csv = new List<string> { "sorun;sekil;ham;naif_GB;naif_GB_ilac;MH;FE_LR;FE_GB;hibrit;hibrit_NC_tam;hibrit_NC_kanit;w_MH;w_LR;w_GB" }; var csv2 = new List<string> { "sorun;vaka;AUC_naif;AUC_MH;AUC_LR;AUC_GB;AUC_hibrit" };
        foreach (var d in new[] { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" })
        {
            var y = D.Y[d]; var h = Hybrid(D, y, fold, bias, 20, true); var n1 = Boost(D, y, all, false, false, 80); var n2 = Boost(D, y, all, false, true, 80);
            o.AppendLine(d + " vaka=" + y.Sum(v => (int)v) + "  agirlik MH/LR/GB=" + string.Join("/", h.W.Select(F)) + "  gorulmemis ilacta ilac-ici AUC: naif " + F(h.AucN) + " MH " + F(h.AucL[0]) + " LR " + F(h.AucL[1]) + " GB " + F(h.AucL[2]) + " HIBRIT " + h.AucS.ToString("0.000", IC));
            csv2.Add(string.Join(";", new[] { d, y.Sum(v => (int)v).ToString(), h.AucN.ToString("0.000", IC), h.AucL[0].ToString("0.000", IC), h.AucL[1].ToString("0.000", IC), h.AucL[2].ToString("0.000", IC), h.AucS.ToString("0.000", IC) }));
            for (int f = 0; f < 3; f++)
            {
                double s = StackC(D, h, f, 3), b = 0; for (int l = 0; l < 3; l++) b += h.W[l] * bias[l][f];
                var v = new[] { Crude(D, y, f), Contrast(D, n1, f, 3), Contrast(D, n2, f, 3), Contrast(D, h.L[0], f, 50), Contrast(D, h.L[1], f, 3), Contrast(D, h.L[2], f, 3), s, s - b, s - Shrink(b, SEN[f]) }.Select(q => F(Math.Exp(q))).ToArray();
                o.AppendLine("   " + FN[f] + ": ham " + v[0] + " | naif GB " + v[1] + " | naif GB+ilac " + v[2] + " | MH " + v[3] + " | FE-LR " + v[4] + " | FE-GB " + v[5] + " | hibrit " + v[6] + " | hibrit-NC tam " + v[7] + " | hibrit-NC kanit-agirlikli " + v[8]);
                csv.Add(d + ";" + FN[f] + ";" + string.Join(";", v) + ";" + string.Join(";", h.W.Select(F)));
            }
        }
        File.WriteAllLines(Path.Combine(outDir, "pilot_gercek_veri.csv"), csv, new UTF8Encoding(true)); File.WriteAllLines(Path.Combine(outDir, "pilot_auc.csv"), csv2, new UTF8Encoding(true));
        return o.ToString();
    }

    // Semi-synthetic truth test: real children, drugs and forms; simulated outcomes with a KNOWN form effect for "Oral sivi".
    // share = how much of the unmeasured confounding is also seen by the negative control (1 = perfect control)
    public static string Simulate(string dir, string outDir, int reps, int seed, int[] scen, string tag)
    {
        var D = Build(dir); var o = new StringBuilder(); int f = 1; var csv = new List<string> { "senaryo;yontem;gercek_OR;ortalama_OR;log_RMSE" };
        var frac = new double[D.G]; var cnt = new double[D.G]; for (int i = 0; i < D.N; i++) { cnt[D.Drug[i]]++; frac[D.Drug[i]] += D.X[f][i]; } for (int g = 0; g < D.G; g++) frac[g] /= cnt[g];
        var names = new[] { "ham", "naif GB", "naif GB+ilac", "MH", "FE-LR", "FE-GB", "hibrit", "hibrit-NC tam", "hibrit-NC kanit" };
        foreach (var sc in new[] { new { T = 1.0, S = 1.0, U = 0.5 }, new { T = 3.0, S = 1.0, U = 0.5 }, new { T = 3.0, S = 0.5, U = 0.5 }, new { T = 3.0, S = 0.0, U = 0.0 }, new { T = 1.0, S = 0.0, U = 0.0 } }.Where((q, k) => scen.Contains(k)))
        {
            var est = new double[reps][];
            for (int r = 0; r < reps; r++)
            {
                var rnd = new Random(seed + r); var a1 = new double[D.G]; var a2 = new double[D.G]; Func<double> z = () => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
                for (int g = 0; g < D.G; g++) { a1[g] = -4.6 + 2.0 * frac[g] + 0.6 * z(); a2[g] = -3.2 + 0.6 * z(); }
                var y = new byte[D.N]; var c = new byte[D.N];
                for (int i = 0; i < D.N; i++)
                {
                    // U: unmeasured trait (e.g. home use), more common with liquids; raises reporting of everything
                    double u = rnd.NextDouble() < (D.X[f][i] == 1 ? 0.7 : 0.35) ? 1 : 0, age = (D.X[3][i] - 6) / 4.0;
                    double e1 = a1[D.Drug[i]] - 0.2 * age + 0.4 * D.X[5][i] + 2 * sc.U * u + Math.Log(sc.T) * D.X[f][i], e2 = a2[D.Drug[i]] - 0.2 * age + 0.2 * D.X[5][i] + 2 * sc.U * sc.S * u;
                    y[i] = (byte)(rnd.NextDouble() < 1 / (1 + Math.Exp(-e1)) ? 1 : 0); c[i] = (byte)(rnd.NextDouble() < 1 / (1 + Math.Exp(-e2)) ? 1 : 0);
                }
                var all = Enumerable.Range(0, D.N).ToArray(); var fold = Enumerable.Range(0, D.G).Select(g => rnd.Next(5)).ToArray();
                var nl = new Model[3]; var nv = new Model[2]; Parallel.Invoke(() => nl[0] = Mh(D, c, all), () => nl[1] = FeLogit(D, c, all), () => nl[2] = Boost(D, c, all, true, false, 80), () => nv[0] = Boost(D, y, all, false, false, 80), () => nv[1] = Boost(D, y, all, false, true, 80));
                var bias = nl.Select(m => Enumerable.Range(0, 3).Select(q => Contrast(D, m, q, 10)).ToArray()).ToArray();
                var SEN = nl[0].SE; var h = Hybrid(D, y, fold, bias, 20, false); double s = StackC(D, h, f, 10), b = 0; for (int l = 0; l < 3; l++) b += h.W[l] * bias[l][f];
                est[r] = new[] { Crude(D, y, f), Contrast(D, nv[0], f, 10), Contrast(D, nv[1], f, 10), h.L[0].MH[f], Contrast(D, h.L[1], f, 10), Contrast(D, h.L[2], f, 10), s, s - b, s - Shrink(b, SEN[f]) };
            }
            string nm = "gercek OR=" + F(sc.T) + ", kontrolun gordugu gizli karistirici %" + (100 * sc.S * (sc.U > 0 ? 1 : 0)) + (sc.U == 0 ? " (gizli karistirici yok)" : "");
            o.AppendLine(nm + ": " + string.Join(" | ", names.Select((n, k) => n + " " + F(Math.Exp(est.Average(e => e[k]))) + " [hata " + F(Math.Sqrt(est.Average(e => Math.Pow(e[k] - Math.Log(sc.T), 2)))) + "]")));
            for (int k = 0; k < names.Length; k++) csv.Add(nm + ";" + names[k] + ";" + F(sc.T) + ";" + F(Math.Exp(est.Average(e => e[k]))) + ";" + F(Math.Sqrt(est.Average(e => Math.Pow(e[k] - Math.Log(sc.T), 2)))));
        }
        File.WriteAllLines(Path.Combine(outDir, "pilot_simulasyon_" + tag + ".csv"), csv, new UTF8Encoding(true)); return o.ToString();
    }

    // ---- explanation layer: exact Shapley values over grouped players ----
    static double[] Shapley(int P, Func<int, double> v)
    {
        var val = new double[1 << P]; for (int m = 0; m < val.Length; m++) val[m] = v(m);
        var fact = new double[P + 1]; fact[0] = 1; for (int i = 1; i <= P; i++) fact[i] = fact[i - 1] * i; var phi = new double[P];
        for (int p = 0; p < P; p++) for (int m = 0; m < val.Length; m++) if ((m >> p & 1) == 0) { int s = 0; for (int q = 0; q < P; q++) s += m >> q & 1; phi[p] += fact[s] * fact[P - s - 1] / fact[P] * (val[m | 1 << p] - val[m]); }
        return phi;
    }
    public static string Explain(string dir, string outDir)
    {
        var D = Build(dir); var o = new StringBuilder(); var all = Enumerable.Range(0, D.N).ToArray(); var rnd = new Random(11); var fold = Enumerable.Range(0, D.G).Select(g => rnd.Next(5)).ToArray();
        var csv = new List<string> { "tur;sorun;sekil;oyuncu;ort_mutlak_phi" };
        // A) what an ordinary model + SHAP reports
        var pl = new[] { "ilac", "sekil", "yas", "cinsiyet", "raporlayan", "ulke", "yil" }; var map = new[] { new[] { 8 }, new[] { 0, 1, 2 }, new[] { 3 }, new[] { 4 }, new[] { 5 }, new[] { 6 }, new[] { 7 } };
        foreach (var d in new[] { "TAT", "DOZ", "UYGULAMA" })
        {
            var m = Boost(D, D.Y[d], all, false, true, 80); var ex = Enumerable.Range(0, 150).Select(q => rnd.Next(D.N)).ToArray(); var bg = Enumerable.Range(0, 40).Select(q => rnd.Next(D.N)).ToArray();
            var phi = new double[ex.Length][];
            Parallel.For(0, ex.Length, e => { phi[e] = Shapley(7, mask => { double s = 0; foreach (int b in bg) s += m.Score(f => { int p = 0; while (!map[p].Contains(f)) p++; int i = (mask >> p & 1) == 1 ? ex[e] : b; return f == 8 ? m.DrugBin[D.Drug[i]] : D.X[f][i]; }); return s / bg.Length; }); });
            var imp = Enumerable.Range(0, 7).Select(p => phi.Average(v => Math.Abs(v[p]))).ToArray(); double tot = imp.Sum();
            o.AppendLine("Siradan model+SHAP " + d + ": " + string.Join(", ", Enumerable.Range(0, 7).OrderByDescending(p => imp[p]).Select(p => pl[p] + " %" + (100 * imp[p] / tot).ToString("0", IC))));
            for (int p = 0; p < 7; p++) csv.Add("siradan;" + d + ";;" + pl[p] + ";" + imp[p].ToString("0.0000", IC));
        }
        // B) contrastive explanation: why is the form effect larger for one child than for another? threshold = same quantity on the negative control
        var mods = new[] { "yas", "raporlayan", "ulke", "yil", "cinsiyet" }; var mf = new[] { 3, 5, 6, 7, 4 };
        Func<string, Fit> fit = d => Hybrid(D, D.Y[d], fold, null, 0, false); var nc = fit("KONTROL");
        foreach (var t in new[] { Tuple.Create("TAT", 0), Tuple.Create("TAT", 1), Tuple.Create("UYGULAMA", 1), Tuple.Create("URUN", 1) })
        {
            int F0 = t.Item2; var h = fit(t.Item1); var rows = all.Where(i => D.X[F0][i] == 1).ToArray(); var ex = Enumerable.Range(0, 200).Select(q => rows[rnd.Next(rows.Length)]).ToArray(); var bg = Enumerable.Range(0, 40).Select(q => rows[rnd.Next(rows.Length)]).ToArray();
            Func<Fit, double[]> run = H =>
            {
                var phi = new double[ex.Length][];
                Parallel.For(0, ex.Length, e => { phi[e] = Shapley(5, mask => { double s = 0; foreach (int b in bg) { Func<int, int> z = f => { int p = Array.IndexOf(mf, f); return D.X[f][(mask >> p & 1) == 1 ? ex[e] : b]; }; for (int l = 0; l < 3; l++) if (H.W[l] > 0) s += H.W[l] * (H.L[l].Score(f => f < 3 ? (f == F0 ? 1 : 0) : z(f)) - H.L[l].Score(f => f < 3 ? 0 : z(f))); } return s / bg.Length; }); });
                return Enumerable.Range(0, 5).Select(p => phi.Average(v => Math.Abs(v[p]))).ToArray();
            };
            var a = run(h); nc.W = h.W; var n0 = run(nc);
            o.AppendLine("Karsilastirmali SHAP " + t.Item1 + "/" + FN[F0] + ": " + string.Join(", ", Enumerable.Range(0, 5).OrderByDescending(p => a[p]).Select(p => mods[p] + " " + a[p].ToString("0.00", IC) + " (kontrol " + n0[p].ToString("0.00", IC) + ")")));
            for (int p = 0; p < 5; p++) { csv.Add("karsilastirmali;" + t.Item1 + ";" + FN[F0] + ";" + mods[p] + ";" + a[p].ToString("0.0000", IC)); csv.Add("kontrol_esigi;" + t.Item1 + ";" + FN[F0] + ";" + mods[p] + ";" + n0[p].ToString("0.0000", IC)); }
        }
        File.WriteAllLines(Path.Combine(outDir, "pilot_xai.csv"), csv, new UTF8Encoding(true)); return o.ToString();
    }

    // ---- external test: train on FDA data without Canadian cases, score Canada Vigilance cases ----
    static string AucCi(Data D, byte[] y, double[] s)
    {
        var num = new double[D.G]; var den = new double[D.G];
        foreach (var g in Enumerable.Range(0, D.N).GroupBy(i => D.Drug[i])) { var idx = g.ToArray(); int p = idx.Count(i => y[i] == 1); if (p == 0 || p == idx.Length) continue; num[g.Key] = p * Auc(D, y, idx, idx.Select(i => s[i]).ToArray()); den[g.Key] = p; }
        var rnd = new Random(5); var b = new List<double>(); for (int r = 0; r < 2000; r++) { double a = 0, c = 0; for (int k = 0; k < D.G; k++) { int g = rnd.Next(D.G); a += num[g]; c += den[g]; } if (c > 0) b.Add(a / c); } b.Sort();
        return (num.Sum() / den.Sum()).ToString("0.00", IC) + " (" + b[(int)(0.025 * b.Count)].ToString("0.00", IC) + "-" + b[(int)(0.975 * b.Count)].ToString("0.00", IC) + ")";
    }
    public static string Transfer(string fda, HashSet<string> drop, string can, string outDir)
    {
        var D = Build(fda, drop); var T = Build(can, null, 2); var o = new StringBuilder(); var all = Enumerable.Range(0, D.N).ToArray(); var rnd = new Random(7); var fold = Enumerable.Range(0, D.G).Select(g => rnd.Next(5)).ToArray();
        o.AppendLine("egitim (FDA, Kanada haric) " + D.N + " vaka " + D.G + " ilac; sinama (Kanada) " + T.N + " vaka " + T.G + " ilac"); var csv = new List<string> { "sorun;kanada_vaka;AUC_siradan;AUC_hibrit" };
        var nc = Hybrid(D, D.Y["KONTROL"], fold, null, 0, false); var bias = nc.L.Select(m => Enumerable.Range(0, 3).Select(f => Contrast(D, m, f, 3)).ToArray()).ToArray();
        foreach (var d in new[] { "DOZ", "URUN", "UYGULAMA" })
        {
            var y = D.Y[d]; var h = Hybrid(D, y, fold, bias, 20, false); var n1 = Boost(D, y, all, false, false, 80); var s = new double[T.N]; var s1 = new double[T.N];
            for (int i = 0; i < T.N; i++) { for (int l = 0; l < 3; l++) if (h.W[l] > 0) s[i] += h.W[l] * h.L[l].Score(T.X, i, -1, 0); s1[i] = n1.Score(T.X, i, -1, 0); }
            string a = AucCi(T, T.Y[d], s1), b = AucCi(T, T.Y[d], s); int ev = T.Y[d].Sum(v => (int)v); o.AppendLine(d + " Kanada vaka " + ev + ": siradan " + a + " | hibrit " + b); csv.Add(d + ";" + ev + ";" + a + ";" + b);
        }
        File.WriteAllLines(Path.Combine(outDir, "kanada_hibrit_auc.csv"), csv, new UTF8Encoding(true)); return o.ToString();
    }
}