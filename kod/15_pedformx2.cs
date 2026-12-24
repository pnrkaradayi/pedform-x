// PedForm-X v2 (compile with 03_analiz.cs and 07_pilot_hibrit.cs).
//
// What is different from the pilot:
//   L4 IPTW   a fourth learner built on the EXPOSURE side (within-drug propensity for receiving the
//             child form, controls reweighted to the treated covariate distribution). L1-L3 all model
//             the outcome, so the ensemble now contains one estimator that stays consistent when the
//             outcome models are wrong.
//   WEIGHTS   convex weights are no longer chosen by predictive fit. They are chosen on SYNTHETIC
//             CONTROL PROBLEMS generated from the real data with a known answer, by minimising the
//             error against that answer. Predictive fit and unbiased effect estimation are not the
//             same objective; we optimise the one we report.
//   NULL      the eight lumped control events are replaced by K separate negative-control outcomes.
//             Their estimates give an empirical null (mean mu, between-control spread tau) per form.
//             Calibration subtracts mu AND widens the interval by tau, instead of only shifting the
//             point estimate as the pilot did.
//   SE        conservative: the stack SE assumes the learners are perfectly correlated. The coverage
//             experiment checks whether that is enough.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

public static class PedFormX
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString("0.00", IC); }
    static string F3(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString("0.000", IC); }
    public static readonly string[] LN = { "MH", "FE-LR", "FE-GB", "IPTW" };
    static readonly string[] SOLID = { "Tablet", "Uzatilmis tablet", "Kapsul" };

    // negative-control events: cannot plausibly be caused by the physical form of the medicine.
    // the design is within-drug, so an event caused by the DRUG is still an admissible control.
    public static readonly string[] NCPT = {
        "Pyrexia", "Nasopharyngitis", "Upper respiratory tract infection", "Headache", "Cough", "Influenza",
        "Ear infection", "Rhinorrhoea", "Otitis media", "Sinusitis", "Pharyngitis", "Bronchitis",
        "Conjunctivitis", "Gastroenteritis viral", "Urinary tract infection", "Pneumonia", "Fall",
        "Contusion", "Arthralgia", "Back pain", "Pain in extremity", "Epistaxis", "Insomnia", "Anxiety",
        "Dizziness", "Fatigue", "Seizure", "Nasal congestion" };

    public class Pack
    {
        public HybridPilot.Data D;
        public List<byte[]> NC = new List<byte[]>();
        public List<string> NCName = new List<string>();
        public List<string> Drugs = new List<string>();
        public string DrugName(int g) { return g >= 0 && g < Drugs.Count ? Drugs[g] : "-"; }
    }

    // ---------- data ----------
    public static Pack Build(string dir, int min, int ncMin) { return Build(dir, min, ncMin, null); }
    public static Pack Build(string dir, int min, int ncMin, HashSet<string> drop)
    {
        var all = FaersAnalysis.Load(dir, new StringBuilder(), new Dictionary<string, int>());
        var FN = HybridPilot.FN;
        var c = all.Where(x => (drop == null || !drop.Contains(x.Id)) && (SOLID.Contains(x.Form) || FN.Contains(x.Form))).ToList();
        var ok = new HashSet<string>(c.GroupBy(x => x.Drug)
            .Where(g => g.Any(x => SOLID.Contains(x.Form)) && g.Any(x => FN.Contains(x.Form)) && g.Count() >= min)
            .Select(g => g.Key));
        c = c.Where(x => ok.Contains(x.Drug)).ToList();
        var order = ok.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var id = order.Select((x, i) => new { x, i }).ToDictionary(q => q.x, q => q.i);

        var D = new HybridPilot.Data { N = c.Count, G = id.Count, Drug = c.Select(x => id[x.Drug]).ToArray(), X = new byte[HybridPilot.NF][] };
        for (int f = 0; f < 3; f++) { string n = FN[f]; D.X[f] = c.Select(x => (byte)(x.Form == n ? 1 : 0)).ToArray(); }
        D.X[3] = c.Select(x => (byte)x.AgeY).ToArray();
        D.X[4] = c.Select(x => (byte)(x.Sex == "F" ? 1 : x.Sex == "M" ? 2 : 0)).ToArray();
        D.X[5] = c.Select(x => (byte)(x.Rep == "Yakin/tuketici" ? 1 : 0)).ToArray();
        D.X[6] = c.Select(x => (byte)(x.Us == "ABD" ? 1 : 0)).ToArray();
        D.X[7] = c.Select(x => (byte)Math.Max(0, int.Parse(x.Day.Substring(0, 4)) - 2014)).ToArray();
        foreach (var k in FaersAnalysis.Domains.Keys) { string q = k; D.Y[q] = c.Select(x => (byte)(x.Y[q] ? 1 : 0)).ToArray(); }

        var P = new Pack { D = D, Drugs = order };
        var row = new Dictionary<string, int>();
        for (int i = 0; i < c.Count; i++) if (!row.ContainsKey(c[i].Id)) row[c[i].Id] = i;
        var want = new HashSet<string>(NCPT);
        var hit = new Dictionary<string, byte[]>();
        foreach (string t in NCPT) hit[t] = new byte[c.Count];
        using (var sr = new StreamReader(Path.Combine(dir, "reaksiyon.tsv")))
        {
            sr.ReadLine(); string ln;
            while ((ln = sr.ReadLine()) != null)
            {
                int tab = ln.IndexOf('\t'); if (tab < 0) continue;
                string pt = ln.Substring(tab + 1); if (!want.Contains(pt)) continue;
                int i; if (row.TryGetValue(ln.Substring(0, tab), out i)) hit[pt][i] = 1;
            }
        }
        foreach (string t in NCPT)
        {
            int n = hit[t].Sum(v => (int)v); if (n < ncMin) continue;
            P.NC.Add(hit[t]); P.NCName.Add(t + " (" + n + ")");
        }
        return P;
    }

    // ---------- L4: within-drug propensity and ATT reweighting ----------
    static double[] Cov(HybridPilot.Data D, int i)
    {
        double age = (D.X[3][i] - 6) / 4.0;
        return new[] { age, age * age, D.X[4][i] == 1 ? 1.0 : 0, D.X[5][i] - 0.4, D.X[6][i] - 0.6, (D.X[7][i] - 6) / 4.0 };
    }
    static double[] Solve(double[,] A0, double[] b0, int n)
    {
        var A = (double[,])A0.Clone(); var b = (double[])b0.Clone();
        for (int i = 0; i < n; i++)
        {
            int p = i; for (int r = i + 1; r < n; r++) if (Math.Abs(A[r, i]) > Math.Abs(A[p, i])) p = r;
            if (p != i) { for (int cc = 0; cc < n; cc++) { double t = A[i, cc]; A[i, cc] = A[p, cc]; A[p, cc] = t; } double u = b[i]; b[i] = b[p]; b[p] = u; }
            for (int r = i + 1; r < n; r++) { double fr = A[r, i] / A[i, i]; if (fr == 0) continue; for (int cc = i; cc < n; cc++) A[r, cc] -= fr * A[i, cc]; b[r] -= fr * b[i]; }
        }
        for (int i = n - 1; i >= 0; i--) { for (int cc = i + 1; cc < n; cc++) b[i] -= A[i, cc] * b[cc]; b[i] /= A[i, i]; }
        return b;
    }
    // propensity of receiving form f among {form f, classic}, with drug intercepts
    static double[] Prop(HybridPilot.Data D, int[] idx, byte[] A)
    {
        int n = idx.Length, K = 6; var Z = new double[n][]; for (int j = 0; j < n; j++) Z[j] = Cov(D, idx[j]);
        var B = new double[K]; var s = new double[n];
        double p0 = Math.Min(1 - 1e-4, Math.Max(1e-4, idx.Average(i => (double)A[i])));
        var b = Enumerable.Repeat(Math.Log(p0 / (1 - p0)), D.G).ToArray();
        for (int it = 0; it < 10; it++)
        {
            HybridPilot.Intercepts(D, A, idx, s, b, 3);
            var w = new double[n]; var r = new double[n]; var sw = new double[D.G]; var mz = new double[D.G][];
            for (int g = 0; g < D.G; g++) mz[g] = new double[K];
            for (int j = 0; j < n; j++)
            {
                int g = D.Drug[idx[j]]; double p = 1 / (1 + Math.Exp(-(s[j] + b[g])));
                w[j] = Math.Max(1e-7, p * (1 - p)); r[j] = A[idx[j]] - p; sw[g] += w[j];
                for (int k = 0; k < K; k++) mz[g][k] += w[j] * Z[j][k];
            }
            var M = new double[K, K]; var cvec = new double[K];
            for (int j = 0; j < n; j++)
            {
                int g = D.Drug[idx[j]];
                for (int k = 0; k < K; k++)
                {
                    double zk = Z[j][k] - mz[g][k] / sw[g]; cvec[k] += zk * r[j];
                    for (int l = k; l < K; l++) M[k, l] += w[j] * zk * (Z[j][l] - mz[g][l] / sw[g]);
                }
            }
            for (int k = 0; k < K; k++) { for (int l = 0; l < k; l++) M[k, l] = M[l, k]; M[k, k] += 1.0; cvec[k] -= 1.0 * B[k]; }
            var st = Solve(M, cvec, K); for (int k = 0; k < K; k++) B[k] += Math.Max(-1, Math.Min(1, st[k]));
            for (int j = 0; j < n; j++) { double q = 0; for (int k = 0; k < K; k++) q += B[k] * Z[j][k]; s[j] = q; }
        }
        var e = new double[D.N];
        for (int j = 0; j < n; j++) e[idx[j]] = 1 / (1 + Math.Exp(-(s[j] + b[D.Drug[idx[j]]])));
        return e;
    }
    public static HybridPilot.Model Iptw(HybridPilot.Data D, byte[] y, int[] idx)
    {
        var res = new double[3]; var se = new double[3];
        for (int f = 0; f < 3; f++)
        {
            var sub = idx.Where(i => D.X[f][i] == 1 || D.X[0][i] + D.X[1][i] + D.X[2][i] == 0).ToArray();
            if (sub.Length < 50) { res[f] = 0; se[f] = 10; continue; }
            var A = new byte[D.N]; foreach (int i in sub) A[i] = D.X[f][i];
            var e = Prop(D, sub, A);
            double a = 0.5, b2 = 0.5, c2 = 0.5, d2 = 0.5, s2c = 0, s2d = 0;
            foreach (int i in sub)
            {
                if (A[i] == 1) { if (y[i] == 1) a++; else b2++; }
                else
                {
                    double ei = Math.Min(0.95, Math.Max(0.05, e[i])), w = ei / (1 - ei);
                    if (y[i] == 1) { c2 += w; s2c += w * w; } else { d2 += w; s2d += w * w; }
                }
            }
            res[f] = Math.Log(a * d2 / (b2 * c2));
            se[f] = Math.Sqrt(1 / a + 1 / b2 + s2c / (c2 * c2) + s2d / (d2 * d2));
        }
        return new HybridPilot.Model { MH = res, SE = se };
    }

    // ---------- the four learners on one outcome ----------
    public class Est { public double[][] Th = new double[4][]; public double[] Se = new double[3]; }
    public static Est Learn(HybridPilot.Data D, byte[] y, int trees, int step)
    {
        var all = Enumerable.Range(0, D.N).ToArray(); var E = new Est();
        var mh = HybridPilot.Mh(D, y, all);
        var lr = HybridPilot.FeLogit(D, y, all);
        var gb = HybridPilot.Boost(D, y, all, true, false, trees);
        var ip = Iptw(D, y, all);
        E.Th[0] = mh.MH;
        E.Th[1] = Enumerable.Range(0, 3).Select(f => HybridPilot.Contrast(D, lr, f, step)).ToArray();
        E.Th[2] = Enumerable.Range(0, 3).Select(f => HybridPilot.Contrast(D, gb, f, step)).ToArray();
        E.Th[3] = ip.MH;
        for (int f = 0; f < 3; f++) E.Se[f] = Math.Max(mh.SE[f], ip.SE[f]); // conservative
        return E;
    }
    public static double Stack(Est e, double[] w, int f) { double s = 0; for (int l = 0; l < 4; l++) s += w[l] * e.Th[l][f]; return s; }

    // ---------- empirical null over K negative controls ----------
    public class Null { public double Mu, Tau; }
    public static Null FitNull(double[] th, double[] se)
    {
        int K = th.Length; if (K < 3) return new Null { Mu = K > 0 ? th.Average() : 0, Tau = 0 };
        var w0 = se.Select(s => 1 / Math.Max(1e-6, s * s)).ToArray();
        double sw = w0.Sum(), mu0 = th.Zip(w0, (t, w) => t * w).Sum() / sw;
        double Q = th.Zip(w0, (t, w) => w * (t - mu0) * (t - mu0)).Sum();
        double den = sw - w0.Sum(w => w * w) / sw;
        double tau2 = den > 0 ? Math.Max(0, (Q - (K - 1)) / den) : 0;
        var w1 = se.Select(s => 1 / (s * s + tau2)).ToArray();
        double mu = th.Zip(w1, (t, w) => t * w).Sum() / w1.Sum();
        return new Null { Mu = mu, Tau = Math.Sqrt(tau2) };
    }
    public class Cal { public double Th, Se, Lo, Hi, P; }
    public static Cal Calibrate(double th, double se, Null nu)
    {
        double t = th - nu.Mu, s = Math.Sqrt(se * se + nu.Tau * nu.Tau);
        return new Cal { Th = t, Se = s, Lo = t - 1.96 * s, Hi = t + 1.96 * s, P = 2 * (1 - Phi(Math.Abs(t / s))) };
    }
    static double Phi(double z)
    {
        double t = 1 / (1 + 0.2316419 * Math.Abs(z));
        double d = 0.3989423 * Math.Exp(-z * z / 2);
        double p = d * t * (0.3193815 + t * (-0.3565638 + t * (1.781478 + t * (-1.821256 + t * 1.330274))));
        return z > 0 ? 1 - p : p;
    }

    // ---------- synthetic problems with a known answer, built on the real data ----------
    // baseline risk, drug effects and the covariate mix are taken from a real control outcome, so the
    // confounding structure is the real one; delta is the truth; gamma is an UNMEASURED factor that is
    // more common under the child form (the estimators never see it).
    public static byte[] Synth(HybridPilot.Data D, byte[] yc, int f, double delta, double gamma, double skew, Random r)
    {
        var all = Enumerable.Range(0, D.N).ToArray();
        var m = HybridPilot.FeLogit(D, yc, all);
        var s = new double[D.N]; for (int i = 0; i < D.N; i++) s[i] = m.Score(D.X, i, 0, D.Drug[i]);
        double p0 = Math.Max(1e-5, all.Average(i => (double)yc[i]));
        var b = Enumerable.Repeat(Math.Log(p0 / (1 - p0)), D.G).ToArray();
        HybridPilot.Intercepts(D, yc, all, s, b, 12);
        var y = new byte[D.N];
        for (int i = 0; i < D.N; i++)
        {
            bool ex = D.X[f][i] == 1;
            double pu = ex ? 0.5 + skew : 0.5 - skew;
            double u = r.NextDouble() < pu ? 1 : 0;
            double z = s[i] + b[D.Drug[i]] + (ex ? delta : 0) + gamma * u;
            y[i] = (byte)(r.NextDouble() < 1 / (1 + Math.Exp(-z)) ? 1 : 0);
        }
        return y;
    }

    // ---------- single-shot external validation ----------
    static readonly string[] DOM = { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" };
    class Side { public Null[] Nu = new Null[3]; public Cal[][] R; public int N, G, K; public int[] Cnt; public double[][] Raw; }
    static Side Run1(Pack P, double[] w, int trees, int step)
    {
        var D = P.D; var S = new Side { N = D.N, G = D.G, K = P.NC.Count };
        var nc = new Est[P.NC.Count];
        Parallel.For(0, P.NC.Count, k => nc[k] = Learn(D, P.NC[k], trees, step));
        for (int f = 0; f < 3; f++)
            S.Nu[f] = FitNull(nc.Select(e => Stack(e, w, f)).ToArray(), nc.Select(e => e.Se[f]).ToArray());
        var es = new Est[DOM.Length];
        Parallel.For(0, DOM.Length, d => es[d] = Learn(D, D.Y[DOM[d]], trees, step));
        S.R = new Cal[DOM.Length][]; S.Raw = new double[DOM.Length][]; S.Cnt = new int[DOM.Length];
        for (int d = 0; d < DOM.Length; d++)
        {
            S.Cnt[d] = D.Y[DOM[d]].Sum(v => (int)v); S.R[d] = new Cal[3]; S.Raw[d] = new double[3];
            for (int f = 0; f < 3; f++)
            {
                double th = Stack(es[d], w, f); S.Raw[d][f] = th;
                S.R[d][f] = Calibrate(th, es[d].Se[f], S.Nu[f]);
            }
        }
        return S;
    }
    public static string Validate(string fdaDir, string caDir, string outDir, double[] w, int trees)
    {
        var drop = new HashSet<string>();
        using (var sr = new StreamReader(Path.Combine(fdaDir, "vaka.tsv")))
        {
            sr.ReadLine(); string l;
            while ((l = sr.ReadLine()) != null) { var a = l.Split('\t'); if (a.Length > 7 && a[7] == "CA") drop.Add(a[0]); }
        }
        var o = new StringBuilder();
        o.AppendLine("FAERS'ten cikarilan Kanada kaynakli vaka: " + drop.Count);
        var fp = Build(fdaDir, 10, 40, drop); var cp = Build(caDir, 3, 10, null);
        var A = Run1(fp, w, trees, 3); var B = Run1(cp, w, trees, 1);
        o.AppendLine("FAERS (Kanada disi): vaka=" + A.N + " ilac=" + A.G + " kontrol=" + A.K);
        o.AppendLine("KANADA: vaka=" + B.N + " ilac=" + B.G + " kontrol=" + B.K + " [" + string.Join(", ", cp.NCName) + "]");
        for (int f = 0; f < 3; f++)
            o.AppendLine("bos dagilim " + HybridPilot.FN[f] + ": FDA mu=" + F3(A.Nu[f].Mu) + " tau=" + F3(A.Nu[f].Tau)
                + " | KANADA mu=" + F3(B.Nu[f].Mu) + " tau=" + F3(B.Nu[f].Tau));
        var csv = new List<string> { "sorun;sekil;FDA_vaka;FDA_OR;FDA_alt;FDA_ust;KA_vaka;KA_OR;KA_alt;KA_ust;KA_p;ayni_yon" };
        for (int d = 0; d < DOM.Length; d++)
            for (int f = 0; f < 3; f++)
            {
                var a = A.R[d][f]; var b = B.R[d][f];
                bool same = (a.Th > 0) == (b.Th > 0);
                csv.Add(string.Join(";", new[] { DOM[d], HybridPilot.FN[f], A.Cnt[d].ToString(),
                    F(Math.Exp(a.Th)), F(Math.Exp(a.Lo)), F(Math.Exp(a.Hi)), B.Cnt[d].ToString(),
                    F(Math.Exp(b.Th)), F(Math.Exp(b.Lo)), F(Math.Exp(b.Hi)), F3(b.P), same ? "evet" : "hayir" }));
            }
        File.WriteAllText(Path.Combine(outDir, "v2_kanada_dogrulama.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        o.AppendLine(string.Join("\r\n", csv));
        return o.ToString();
    }

    // ---------- sensitivity analyses: leave-one-ingredient-out and ingredient cluster bootstrap ----------
    static HybridPilot.Data Pick(HybridPilot.Data D, List<int> idx, List<int> drugOf, int g2)
    {
        var R = new HybridPilot.Data { N = idx.Count, G = g2, Drug = drugOf.ToArray(), X = new byte[HybridPilot.NF][] };
        for (int f = 0; f < HybridPilot.NF; f++) { var a = new byte[idx.Count]; for (int i = 0; i < idx.Count; i++) a[i] = D.X[f][idx[i]]; R.X[f] = a; }
        foreach (var kv in D.Y) { var a = new byte[idx.Count]; for (int i = 0; i < idx.Count; i++) a[i] = kv.Value[idx[i]]; R.Y[kv.Key] = a; }
        return R;
    }
    public static string Sens(string dir, string outDir, double[] w, int trees, int boots, int seed)
    {
        var P = Build(dir, 10, 40, null); var D = P.D;
        var byDrug = new List<int>[D.G]; for (int g = 0; g < D.G; g++) byDrug[g] = new List<int>();
        for (int i = 0; i < D.N; i++) byDrug[D.Drug[i]].Add(i);

        var nc = new Est[P.NC.Count];
        Parallel.For(0, P.NC.Count, k => nc[k] = Learn(D, P.NC[k], trees, 3));
        var nu = new Null[3];
        for (int f = 0; f < 3; f++) nu[f] = FitNull(nc.Select(e => Stack(e, w, f)).ToArray(), nc.Select(e => e.Se[f]).ToArray());

        var baseTh = new double[DOM.Length][];
        for (int d = 0; d < DOM.Length; d++)
        {
            var e = Learn(D, D.Y[DOM[d]], trees, 3); baseTh[d] = new double[3];
            for (int f = 0; f < 3; f++) baseTh[d][f] = Calibrate(Stack(e, w, f), e.Se[f], nu[f]).Th;
        }

        // (A) leave one ingredient out
        var loMin = new double[DOM.Length][]; var loMax = new double[DOM.Length][];
        var loMinG = new int[DOM.Length][]; var loMaxG = new int[DOM.Length][];
        for (int d = 0; d < DOM.Length; d++)
        {
            loMin[d] = Enumerable.Repeat(double.MaxValue, 3).ToArray(); loMax[d] = Enumerable.Repeat(double.MinValue, 3).ToArray();
            loMinG[d] = new int[3]; loMaxG[d] = new int[3];
        }
        var loLock = new object();
        Parallel.For(0, D.G, g =>
        {
            var idx = new List<int>(); var dr = new List<int>(); int nx = 0; var map = new int[D.G];
            for (int h = 0; h < D.G; h++) map[h] = h == g ? -1 : nx++;
            for (int i = 0; i < D.N; i++) if (D.Drug[i] != g) { idx.Add(i); dr.Add(map[D.Drug[i]]); }
            var Dg = Pick(D, idx, dr, nx);
            for (int d = 0; d < DOM.Length; d++)
            {
                if (Dg.Y[DOM[d]].Sum(v => (int)v) < 10) continue;
                var e = Learn(Dg, Dg.Y[DOM[d]], trees, 3);
                for (int f = 0; f < 3; f++)
                {
                    double t = Calibrate(Stack(e, w, f), e.Se[f], nu[f]).Th; if (double.IsNaN(t)) continue;
                    lock (loLock)
                    {
                        if (t < loMin[d][f]) { loMin[d][f] = t; loMinG[d][f] = g; }
                        if (t > loMax[d][f]) { loMax[d][f] = t; loMaxG[d][f] = g; }
                    }
                }
            }
        });

        // (B) ingredient cluster bootstrap
        var bs = new double[DOM.Length][][];
        for (int d = 0; d < DOM.Length; d++) { bs[d] = new double[3][]; for (int f = 0; f < 3; f++) bs[d][f] = new double[boots]; }
        Parallel.For(0, boots, b =>
        {
            var rng = new Random(seed + 7919 * b);
            var idx = new List<int>(); var dr = new List<int>();
            for (int j = 0; j < D.G; j++) { int g = rng.Next(D.G); foreach (int i in byDrug[g]) { idx.Add(i); dr.Add(j); } }
            var Db = Pick(D, idx, dr, D.G);
            for (int d = 0; d < DOM.Length; d++)
            {
                var e = Learn(Db, Db.Y[DOM[d]], trees, 3);
                for (int f = 0; f < 3; f++) bs[d][f][b] = Calibrate(Stack(e, w, f), e.Se[f], nu[f]).Th;
            }
        });

        var csv = new List<string> { "sorun;sekil;ana_OR;LOO_min_OR;LOO_min_ilac;LOO_max_OR;LOO_max_ilac;boot_alt;boot_ust;boot_n" };
        for (int d = 0; d < DOM.Length; d++)
            for (int f = 0; f < 3; f++)
            {
                var v = bs[d][f].Where(x => !double.IsNaN(x) && !double.IsInfinity(x)).OrderBy(x => x).ToArray();
                string lo = "-", hi = "-";
                if (v.Length >= 20) { lo = F(Math.Exp(v[(int)(0.025 * v.Length)])); hi = F(Math.Exp(v[(int)(0.975 * (v.Length - 1))])); }
                csv.Add(string.Join(";", new[] { DOM[d], HybridPilot.FN[f], F(Math.Exp(baseTh[d][f])),
                    loMin[d][f] == double.MaxValue ? "-" : F(Math.Exp(loMin[d][f])), P.DrugName(loMinG[d][f]),
                    loMax[d][f] == double.MinValue ? "-" : F(Math.Exp(loMax[d][f])), P.DrugName(loMaxG[d][f]),
                    lo, hi, v.Length.ToString() }));
            }
        File.WriteAllText(Path.Combine(outDir, "v2_duyarlilik.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        return string.Join("\r\n", csv);
    }

    // ---------- calibrated contrastive attribution ----------
    // players are the five case features. the value of a coalition S is the average contrastive effect
    // when the features in S carry their observed values and the rest are held at a reference case.
    // the same quantity is computed on every negative control, which gives each feature its own null.
    public static readonly string[] PN = { "yas", "cinsiyet", "raporlayan", "ulke", "yil" };
    class Val
    {
        public HybridPilot.Data D; public HybridPilot.Model LR, GB; public double WL, WG; public int F, Step; public byte[] Ref;
        public double V(int mask)
        {
            double s = 0; int n = 0, c = 0;
            for (int i = 0; i < D.N; i++)
            {
                if (D.X[F][i] != 1 || c++ % Step != 0) continue;
                int ii = i, mk = mask;
                Func<int, int, Func<int, int>> gen = (frm, dummy) => (q) =>
                    q < 3 ? (frm == q + 1 ? 1 : 0) : q == 8 ? 0 : (((mk >> (q - 3)) & 1) == 1 ? D.X[q][ii] : Ref[q - 3]);
                double a = WL * LR.Score(gen(F + 1, 0)) + WG * GB.Score(gen(F + 1, 0));
                double b = WL * LR.Score(gen(0, 0)) + WG * GB.Score(gen(0, 0));
                s += a - b; n++;
            }
            return n == 0 ? 0 : s / n;
        }
    }
    static double[] Shap(Val v)
    {
        int P = 5; var cache = new Dictionary<int, double>();
        Func<int, double> val = m => { double r; if (!cache.TryGetValue(m, out r)) { r = v.V(m); cache[m] = r; } return r; };
        var phi = new double[P]; var fact = new double[P + 1]; fact[0] = 1;
        for (int i = 1; i <= P; i++) fact[i] = fact[i - 1] * i;
        for (int p = 0; p < P; p++)
            for (int m = 0; m < (1 << P); m++)
            {
                if (((m >> p) & 1) == 1) continue;
                int sz = 0; for (int q = 0; q < P; q++) if (((m >> q) & 1) == 1) sz++;
                double w = fact[sz] * fact[P - sz - 1] / fact[P];
                phi[p] += w * (val(m | (1 << p)) - val(m));
            }
        return phi;
    }
    public static double[][] AttribAll(HybridPilot.Data D, byte[] y, double[] w, int trees, int step)
    {
        var all = Enumerable.Range(0, D.N).ToArray();
        double wl = w[1], wg = w[2]; if (wl + wg < 1e-9) { wl = 0.5; wg = 0.5; }
        var lr = HybridPilot.FeLogit(D, y, all); var gb = HybridPilot.Boost(D, y, all, true, false, trees);
        var res = new double[3][];
        for (int f = 0; f < 3; f++)
            res[f] = Shap(new Val { D = D, LR = lr, GB = gb, WL = wl, WG = wg, F = f, Step = step, Ref = new byte[] { 6, 0, 0, 1, 6 } });
        return res;
    }

    // ---------- final analysis on the real outcomes ----------
    public static string Final(string dir, string outDir, double[] w, int trees, int step, bool doShap)
    {
        var P = Build(dir, 10, 40); var D = P.D; var o = new StringBuilder();
        o.AppendLine("vaka=" + D.N + " ilac=" + D.G + " negatif kontrol=" + P.NC.Count + " agirlik=" + string.Join("/", w.Select(F)));
        int K = P.NC.Count;
        var ncE = new Est[K]; Parallel.For(0, K, k => ncE[k] = Learn(D, P.NC[k], trees, step));
        var nu = new Null[3];
        for (int f = 0; f < 3; f++)
            nu[f] = FitNull(ncE.Select(e => Stack(e, w, f)).ToArray(), ncE.Select(e => e.Se[f]).ToArray());
        for (int f = 0; f < 3; f++)
            o.AppendLine("ampirik bos dagilim " + HybridPilot.FN[f] + ": mu=" + F3(nu[f].Mu) + " (OR " + F(Math.Exp(nu[f].Mu)) + "), tau=" + F3(nu[f].Tau));

        var dom = new[] { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" };
        var csv = new List<string> { "sorun;sekil;vaka;MH;FE_LR;FE_GB;IPTW;yigin;kalibre_OR;alt;ust;p_kalibre" };
        var est = new Est[dom.Length]; Parallel.For(0, dom.Length, d => est[d] = Learn(D, D.Y[dom[d]], trees, step));
        for (int d = 0; d < dom.Length; d++)
        {
            int n = D.Y[dom[d]].Sum(v => (int)v);
            for (int f = 0; f < 3; f++)
            {
                double th = Stack(est[d], w, f); var c = Calibrate(th, est[d].Se[f], nu[f]);
                csv.Add(string.Join(";", new[] { dom[d], HybridPilot.FN[f], n.ToString(),
                    F(Math.Exp(est[d].Th[0][f])), F(Math.Exp(est[d].Th[1][f])), F(Math.Exp(est[d].Th[2][f])), F(Math.Exp(est[d].Th[3][f])),
                    F(Math.Exp(th)), F(Math.Exp(c.Th)), F(Math.Exp(c.Lo)), F(Math.Exp(c.Hi)), F3(c.P) }));
            }
        }
        File.WriteAllText(Path.Combine(outDir, "v2_ana_sonuc.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        o.AppendLine(string.Join("\r\n", csv));
        if (!doShap) return o.ToString();

        var ncA = new double[K][][]; Parallel.For(0, K, k => ncA[k] = AttribAll(D, P.NC[k], w, trees, step));
        var acsv = new List<string> { "sorun;sekil;ozellik;katki;kontrol_ort;kontrol_SS;z;p_kalibre" };
        var dA = new double[dom.Length][][]; Parallel.For(0, dom.Length, d => dA[d] = AttribAll(D, D.Y[dom[d]], w, trees, step));
        for (int d = 0; d < dom.Length; d++)
            for (int f = 0; f < 3; f++)
                for (int p = 0; p < PN.Length; p++)
                {
                    var nullv = Enumerable.Range(0, K).Select(k => ncA[k][f][p]).ToArray();
                    double m = nullv.Average(), sd = Math.Sqrt(nullv.Sum(v => (v - m) * (v - m)) / Math.Max(1, K - 1));
                    double z = sd > 1e-9 ? (dA[d][f][p] - m) / sd : 0;
                    acsv.Add(string.Join(";", new[] { dom[d], HybridPilot.FN[f], PN[p], F3(dA[d][f][p]), F3(m), F3(sd), F(z), F3(2 * (1 - Phi(Math.Abs(z)))) }));
                }
        File.WriteAllText(Path.Combine(outDir, "v2_aciklama.csv"), string.Join("\r\n", acsv), Encoding.UTF8);
        o.AppendLine("aciklama katmani yazildi: v2_aciklama.csv (" + acsv.Count + " satir)");
        return o.ToString();
    }

    static List<double[]> Grid(int step)
    {
        var g = new List<double[]>();
        for (int a = 0; a <= step; a++) for (int b = 0; a + b <= step; b++) for (int c = 0; a + b + c <= step; c++)
            g.Add(new[] { a / (double)step, b / (double)step, c / (double)step, (step - a - b - c) / (double)step });
        return g;
    }

    // ---------- the experiment: choose weights on synthetic controls, then measure on fresh ones ----------
    public static string Develop(string dir, string outDir, int trees, int nullK, int reps, int seed)
    {
        var P = Build(dir, 10, 40); var D = P.D; var o = new StringBuilder();
        o.AppendLine("vaka=" + D.N + " ilac=" + D.G + " negatif kontrol=" + P.NC.Count);
        o.AppendLine("kontroller: " + string.Join(", ", P.NCName));
        int step = 3; // Contrast subsampling
        var rnd = new Random(seed);
        var gamma = new[] { 0.0, 0.7, 1.2 };          // strength of the unmeasured factor
        var delta = new[] { 0.0, Math.Log(1.5), Math.Log(3.0) };
        double skew = 0.2;

        // one scenario = (form, gamma, delta, replicate). each scenario needs its own empirical null,
        // generated with the SAME gamma from other control outcomes.
        var jobs = new List<int[]>();
        for (int f = 0; f < 3; f++) for (int gi = 0; gi < gamma.Length; gi++) for (int di = 0; di < delta.Length; di++) for (int rp = 0; rp < reps; rp++) jobs.Add(new[] { f, gi, di, rp });
        var seeds = jobs.Select(j => rnd.Next()).ToArray();

        var tgt = new Est[jobs.Count];
        var nul = new Est[jobs.Count][];
        Parallel.For(0, jobs.Count, q =>
        {
            int f = jobs[q][0]; double ga = gamma[jobs[q][1]], de = delta[jobs[q][2]];
            var r = new Random(seeds[q]);
            var baseIdx = r.Next(P.NC.Count);
            tgt[q] = Learn(D, Synth(D, P.NC[baseIdx], f, de, ga, skew, r), trees, step);
            var ns = new Est[nullK];
            for (int k = 0; k < nullK; k++)
            {
                var yb = P.NC[(baseIdx + 1 + k) % P.NC.Count];
                ns[k] = Learn(D, Synth(D, yb, f, 0, ga, skew, r), trees, step);
            }
            nul[q] = ns;
        });

        // weight search: half the scenarios develop, half report
        var dev = Enumerable.Range(0, jobs.Count).Where(q => jobs[q][3] % 2 == 0).ToArray();
        var rep = Enumerable.Range(0, jobs.Count).Where(q => jobs[q][3] % 2 == 1).ToArray();
        var grid = Grid(4); double best = double.PositiveInfinity; double[] bw = null;
        foreach (var w in grid)
        {
            double sse = 0;
            foreach (int q in dev)
            {
                int f = jobs[q][0]; double truth = delta[jobs[q][2]];
                var nt = nul[q].Select(e => Stack(e, w, f)).ToArray();
                var ns = nul[q].Select(e => e.Se[f]).ToArray();
                var nu = FitNull(nt, ns);
                var c = Calibrate(Stack(tgt[q], w, f), tgt[q].Se[f], nu);
                sse += (c.Th - truth) * (c.Th - truth);
            }
            if (sse < best) { best = sse; bw = w; }
        }
        o.AppendLine("secilen agirliklar (sentetik kontrollerde hatayi en aza indiren): " + string.Join("/", bw.Select(F)));

        // report on the held-out half, per method
        var csv = new List<string> { "yontem;gercek_OR;gizli_etken;n;ort_OR;yanlilik_log;RMSE_log;kapsama_%" };
        Action<string, Func<int, double[]>> row = (name, est) =>
        {
            foreach (int gi in new[] { 0, 1, 2 })
                foreach (int di in new[] { 0, 1, 2 })
                {
                    var qs = rep.Where(q => jobs[q][1] == gi && jobs[q][2] == di).ToArray();
                    if (qs.Length == 0) continue;
                    double truth = delta[di]; var vals = new List<double>(); int cov = 0;
                    foreach (int q in qs) { var v = est(q); vals.Add(v[0]); if (truth >= v[1] && truth <= v[2]) cov++; }
                    double bias = vals.Average() - truth;
                    double rmse = Math.Sqrt(vals.Sum(v => (v - truth) * (v - truth)) / vals.Count);
                    csv.Add(string.Join(";", new[] { name, F(Math.Exp(truth)), F(gamma[gi]), qs.Length.ToString(),
                        F(Math.Exp(vals.Average())), F3(bias), F3(rmse), F((100.0 * cov) / qs.Length) }));
                }
        };
        for (int l = 0; l < 4; l++)
        {
            int ll = l;
            row(LN[ll], q => { int f = jobs[q][0]; double t = tgt[q].Th[ll][f], s = tgt[q].Se[f]; return new[] { t, t - 1.96 * s, t + 1.96 * s }; });
        }
        row("yigin (kalibrasyonsuz)", q => { int f = jobs[q][0]; double t = Stack(tgt[q], bw, f), s = tgt[q].Se[f]; return new[] { t, t - 1.96 * s, t + 1.96 * s }; });
        row("PedForm-X v2", q =>
        {
            int f = jobs[q][0];
            var nu = FitNull(nul[q].Select(e => Stack(e, bw, f)).ToArray(), nul[q].Select(e => e.Se[f]).ToArray());
            var c = Calibrate(Stack(tgt[q], bw, f), tgt[q].Se[f], nu);
            return new[] { c.Th, c.Lo, c.Hi };
        });
        File.WriteAllText(Path.Combine(outDir, "v2_gelistirme.csv"), string.Join("\r\n", csv), Encoding.UTF8);
        o.AppendLine(string.Join("\r\n", csv));
        File.WriteAllText(Path.Combine(outDir, "v2_agirlik.txt"), string.Join(";", bw.Select(F3)), Encoding.UTF8);
        return o.ToString();
    }
}
