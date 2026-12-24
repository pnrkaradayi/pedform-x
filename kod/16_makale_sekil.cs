// Manuscript figures and cohort description. Compile with 03_analiz.cs + 07_pilot_hibrit.cs + 15_pedformx2.cs
// and System.Drawing.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class Makale
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(double v) { return v.ToString("0.00", IC); }

    // ---------------------------------------------------------------- cohort description
    public static string Desc(string dir)
    {
        var P = PedFormX.Build(dir, 10, 40, null); var D = P.D;
        var o = new StringBuilder();
        o.AppendLine("ANALIZ KOHORTU: vaka=" + D.N + " etken madde=" + D.G);
        int f0 = 0, f1 = 0, f2 = 0;
        for (int i = 0; i < D.N; i++) { if (D.X[0][i] == 1) f0++; else if (D.X[1][i] == 1) f1++; else if (D.X[2][i] == 1) f2++; }
        int cls = D.N - f0 - f1 - f2;
        o.AppendLine("SEKIL: klasik(tablet/kapsul)=" + cls + " esnek kati=" + f0 + " oral sivi=" + f1 + " oral toz=" + f2);
        var ag = new int[3];
        for (int i = 0; i < D.N; i++) ag[D.X[3][i] <= 1 ? 0 : D.X[3][i] <= 5 ? 1 : 2]++;
        o.AppendLine("YAS: 0-1=" + ag[0] + " 2-5=" + ag[1] + " 6-11=" + ag[2]);
        int fem = 0, mal = 0, con = 0, us = 0;
        for (int i = 0; i < D.N; i++) { if (D.X[4][i] == 1) fem++; if (D.X[4][i] == 2) mal++; if (D.X[5][i] == 1) con++; if (D.X[6][i] == 1) us++; }
        o.AppendLine("CINSIYET kiz=" + fem + " erkek=" + mal + " bilinmiyor=" + (D.N - fem - mal)
            + " | RAPORLAYAN tuketici/yakin=" + con + " saglik calisani=" + (D.N - con)
            + " | ULKE ABD=" + us + " ABD disi=" + (D.N - us));
        var yr = new int[3];
        for (int i = 0; i < D.N; i++) yr[D.X[7][i] <= 4 ? 0 : D.X[7][i] <= 8 ? 1 : 2]++;
        o.AppendLine("DONEM 2014-18=" + yr[0] + " 2019-22=" + yr[1] + " 2023-26=" + yr[2]);
        foreach (var k in new[] { "TAT", "OGURME", "UYGULAMA", "DOZ", "URUN", "HAZIRLAMA" })
        {
            var y = D.Y[k]; int n = y.Sum(v => (int)v);
            int a0 = 0, a1 = 0, a2 = 0, a3 = 0;
            for (int i = 0; i < D.N; i++) if (y[i] == 1) { if (D.X[0][i] == 1) a0++; else if (D.X[1][i] == 1) a1++; else if (D.X[2][i] == 1) a2++; else a3++; }
            o.AppendLine("SONUC " + k + " toplam=" + n + " [klasik=" + a3 + " esnek=" + a0 + " sivi=" + a1 + " toz=" + a2 + "]");
        }
        o.AppendLine("NEGATIF KONTROL sayisi=" + P.NC.Count);
        for (int k = 0; k < P.NC.Count; k++) o.AppendLine("  " + P.NCName[k]);
        return o.ToString();
    }

    // ---------------------------------------------------------------- shared drawing helpers
    static Graphics Mk(Bitmap b) { var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.Clear(Color.White); return g; }
    static readonly Color Ink = Color.FromArgb(26, 26, 26), Mid = Color.FromArgb(110, 110, 110), Faint = Color.FromArgb(205, 205, 205);
    static void Str(Graphics g, string s, Font f, Color c, float x, float y, StringAlignment a)
    { using (var br = new SolidBrush(c)) using (var sf = new StringFormat { Alignment = a, LineAlignment = StringAlignment.Center }) g.DrawString(s, f, br, x, y, sf); }

    static readonly string[] DomTR = { "TAT", "OGURME", "HAZIRLAMA", "UYGULAMA", "DOZ", "URUN" };
    static readonly string[] DomEN = { "Palatability", "Retching / gagging", "Preparation", "Administration", "Dosing", "Product quality" };
    static readonly string[] FrmEN = { "Flexible solid", "Oral liquid", "Oral powder" };

    class Row { public string Dom, Frm; public double Or, Lo, Hi, Q; public int N; }

    static List<Row> ReadMain(string csv)
    {
        var L = new List<Row>();
        foreach (var l in File.ReadAllLines(csv).Skip(1))
        {
            var a = l.Split(';'); if (a.Length < 12) continue;
            L.Add(new Row
            {
                Dom = a[0], Frm = a[1], N = int.Parse(a[2], IC),
                Or = double.Parse(a[8], IC), Lo = double.Parse(a[9], IC), Hi = double.Parse(a[10], IC), Q = double.Parse(a[11], IC)
            });
        }
        return L;
    }

    // ---------------------------------------------------------------- Figure 2: forest plot
    // q values are supplied (BH-adjusted) in the same order as the CSV rows.
    public static void Forest(string csv, double[] q, string outPng)
    {
        var rows = ReadMain(csv);
        for (int i = 0; i < rows.Count && i < q.Length; i++) rows[i].Q = q[i];
        int W = 1800, H = 1520;
        using (var bmp = new Bitmap(W, H)) using (var g = Mk(bmp))
        using (var fT = new Font("Segoe UI Semibold", 25f)) using (var fL = new Font("Segoe UI", 21f))
        using (var fS = new Font("Segoe UI", 19f)) using (var fD = new Font("Segoe UI Semibold", 21f))
        {
            float left = 330, right = 1180, top = 150, bot = H - 180;
            double lo = Math.Log(0.3), hi = Math.Log(16);
            Func<double, float> X = v => (float)(left + (Math.Log(v) - lo) / (hi - lo) * (right - left));

            Str(g, "Calibrated dosage-form effects within the same active ingredient", fT, Ink, 40, 42, StringAlignment.Near);

            // grid
            double[] ticks = { 0.3, 0.5, 1, 2, 4, 8, 16 };
            using (var pf = new Pen(Faint, 1.6f))
                foreach (var t in ticks) { g.DrawLine(pf, X(t), top, X(t), bot); Str(g, t.ToString(IC), fS, Mid, X(t), bot + 34, StringAlignment.Center); }
            using (var p1 = new Pen(Mid, 2.4f)) g.DrawLine(p1, X(1), top, X(1), bot);
            Str(g, "Odds ratio (log scale)", fL, Ink, (left + right) / 2, bot + 76, StringAlignment.Center);
            Str(g, "OR (95% CI)", fD, Ink, 1290, top - 46, StringAlignment.Near);
            Str(g, "q", fD, Ink, 1700, top - 46, StringAlignment.Center);

            float rowH = (bot - top) / 24f, y = top + rowH * 0.5f;
            for (int d = 0; d < DomTR.Length; d++)
            {
                var sub = rows.Where(r => r.Dom == DomTR[d]).ToList(); if (sub.Count == 0) continue;
                Str(g, DomEN[d] + "   (n = " + sub[0].N + ")", fD, Ink, 40, y, StringAlignment.Near);
                y += rowH;
                for (int k = 0; k < sub.Count; k++)
                {
                    var r = sub[k]; float yy = y + k * rowH;
                    Str(g, FrmEN[k], fL, Ink, 318, yy, StringAlignment.Far);
                    float a = Math.Max(X(0.3), X(r.Lo)), b = Math.Min(X(16), X(r.Hi)), c = X(Math.Min(16, Math.Max(0.3, r.Or)));
                    bool sig = r.Q < 0.05;
                    using (var pc = new Pen(Ink, sig ? 3.2f : 2.2f))
                    {
                        g.DrawLine(pc, a, yy, b, yy);
                        g.DrawLine(pc, a, yy - 9, a, yy + 9); g.DrawLine(pc, b, yy - 9, b, yy + 9);
                    }
                    if (sig) using (var br = new SolidBrush(Ink)) g.FillRectangle(br, c - 10, yy - 10, 20, 20);
                    else { using (var br = new SolidBrush(Color.White)) g.FillEllipse(br, c - 9, yy - 9, 18, 18); using (var pc = new Pen(Ink, 2.4f)) g.DrawEllipse(pc, c - 9, yy - 9, 18, 18); }
                    Str(g, F(r.Or) + " (" + F(r.Lo) + "\u2013" + F(r.Hi) + ")", fL, Ink, 1290, yy, StringAlignment.Near);
                    Str(g, r.Q < 0.001 ? "<0.001" : r.Q.ToString("0.000", IC), fL, sig ? Ink : Mid, 1700, yy, StringAlignment.Center);
                }
                y += rowH * sub.Count;
            }
            using (var pb = new Pen(Faint, 1.6f)) g.DrawLine(pb, 40, H - 92, W - 40, H - 92);
            Str(g, "Filled squares: significant after Benjamini\u2013Hochberg correction (q < 0.05). Open circles: not significant.", fS, Mid, 40, H - 62, StringAlignment.Near);
            Str(g, "Reference category: conventional tablet or capsule of the same active ingredient. Intervals are calibrated against the empirical null distribution.", fS, Mid, 40, H - 28, StringAlignment.Near);
            bmp.Save(outPng, ImageFormat.Png);
        }
    }

    // ---------------------------------------------------------------- Figure 3: attribution heat map
    public static void Attrib(string csv, string outPng)
    {
        var map = new Dictionary<string, double[]>(); var pv = new Dictionary<string, double[]>();
        var feats = new[] { "yas", "cinsiyet", "raporlayan", "ulke", "yil" };
        var featEN = new[] { "Age", "Sex", "Reporter", "Country", "Year" };
        foreach (var l in File.ReadAllLines(csv).Skip(1))
        {
            var a = l.Split(';'); if (a.Length < 8) continue;
            string k = a[0] + "|" + a[1]; int j = Array.IndexOf(feats, a[2]); if (j < 0) continue;
            if (!map.ContainsKey(k)) { map[k] = new double[5]; pv[k] = new double[5]; }
            map[k][j] = double.Parse(a[6], IC); pv[k][j] = double.Parse(a[7], IC);
        }
        int W = 1500, H = 1420;
        using (var bmp = new Bitmap(W, H)) using (var g = Mk(bmp))
        using (var fT = new Font("Segoe UI Semibold", 25f)) using (var fL = new Font("Segoe UI", 20f))
        using (var fS = new Font("Segoe UI", 18f)) using (var fD = new Font("Segoe UI Semibold", 20f))
        {
            float left = 470, top = 180, cw = 150, ch = 50, gap = 2f;
            Str(g, "Calibrated contrastive attribution", fT, Ink, 40, 42, StringAlignment.Near);
            Str(g, "Standardised contribution (z) of each case characteristic to the form effect, relative to the negative-control band",
                fS, Mid, 40, 84, StringAlignment.Near);
            for (int j = 0; j < 5; j++) Str(g, featEN[j], fD, Ink, left + j * cw + cw / 2, top - 32, StringAlignment.Center);

            float y = top;
            for (int d = 0; d < DomTR.Length; d++)
            {
                Str(g, DomEN[d], fD, Ink, 40, y + ch * 1.5f + gap * 2, StringAlignment.Near);
                for (int k = 0; k < 3; k++)
                {
                    string key = DomTR[d] + "|" + (k == 0 ? "Esnek kati" : k == 1 ? "Oral sivi" : "Oral toz");
                    Str(g, FrmEN[k], fL, Ink, left - 22, y + ch / 2, StringAlignment.Far);
                    for (int j = 0; j < 5; j++)
                    {
                        double z = map.ContainsKey(key) ? map[key][j] : 0, p = pv.ContainsKey(key) ? pv[key][j] : 1;
                        using (var br = new SolidBrush(Div(z))) g.FillRectangle(br, left + j * cw, y, cw - gap, ch - gap);
                        if (p < 0.05)
                        {
                            Str(g, F(z), fS, Math.Abs(z) > 3.2 ? Color.White : Ink, left + j * cw + cw / 2 - 10, y + ch / 2, StringAlignment.Center);
                            Str(g, "*", fD, Math.Abs(z) > 3.2 ? Color.White : Ink, left + j * cw + cw - 24, y + ch / 2 - 4, StringAlignment.Center);
                        }
                        else Str(g, F(z), fS, Mid, left + j * cw + cw / 2, y + ch / 2, StringAlignment.Center);
                    }
                    y += ch;
                }
                y += 16;
            }
            // legend
            float lx = left, ly = H - 110;
            for (int s = 0; s <= 40; s++) using (var br = new SolidBrush(Div(-5 + 10.0 * s / 40))) g.FillRectangle(br, lx + s * 16, ly, 17, 32);
            Str(g, "\u22125", fS, Mid, lx, ly + 54, StringAlignment.Center);
            Str(g, "0", fS, Mid, lx + 20 * 16 + 8, ly + 54, StringAlignment.Center);
            Str(g, "+5", fS, Mid, lx + 40 * 16 + 16, ly + 54, StringAlignment.Center);
            Str(g, "z", fD, Ink, lx - 30, ly + 16, StringAlignment.Far);
            Str(g, "* p < 0.05 against the band", fS, Mid, lx + 41 * 16 + 30, ly + 16, StringAlignment.Near);
            bmp.Save(outPng, ImageFormat.Png);
        }
    }

    // ---------------------------------------------------------------- Figure 1: workflow
    class Box { public float X, Y, W, H; public string[] L; public int Style; }
    public static void Workflow(string outPng)
    {
        int W = 1900, H = 910;
        var stages = new[] { "A  Data and design", "B  Candidate learners", "C  Weighting and calibration", "D  Attribution and validation" };
        float[] cx = { 60, 530, 1000, 1470 }; float cw = 390;
        var boxes = new List<Box>();
        Action<int, float, float, int, string[]> add = (c, y, h, st, lines) =>
            boxes.Add(new Box { X = cx[c], Y = y, W = cw, H = h, L = lines, Style = st });

        add(0, 150, 100, 1, new[] { "FAERS quarterly files", "2014 Q1 \u2013 2026 Q2" });
        add(0, 280, 100, 0, new[] { "Deduplication and", "paediatric selection (0\u201311 y)" });
        add(0, 410, 130, 0, new[] { "Dosage-form grouping", "from the primary suspect drug", "(exposure)" });
        add(0, 570, 130, 0, new[] { "MedDRA PT mapping to six", "problem domains and 26", "negative-control outcomes" });
        add(0, 730, 130, 2, new[] { "Within-ingredient cohort", "39 889 cases, 187 ingredients", "(both form classes marketed)" });

        add(1, 150, 100, 0, new[] { "L1  Mantel\u2013Haenszel", "stratified odds ratio" });
        add(1, 280, 100, 0, new[] { "L2  Fixed-effect logistic", "with form \u00d7 covariate terms" });
        add(1, 410, 100, 0, new[] { "L3  Fixed-effect gradient", "boosting, drug intercepts" });
        add(1, 540, 100, 0, new[] { "L4  Within-ingredient", "propensity score, ATT (IPTW)" });
        add(1, 700, 160, 1, new[] { "Synthetic control problems", "built on a real negative control:", "known effect \u03b4 plus a hidden", "confounder u (not given to L1\u2013L4)" });

        add(2, 150, 130, 2, new[] { "Weight selection", "convex weights minimising error", "on the synthetic problems" });
        add(2, 310, 130, 0, new[] { "26 negative-control outcomes", "estimated with the same", "weighted learner" });
        add(2, 470, 130, 1, new[] { "Empirical null distribution", "location \u03bc and between-control", "heterogeneity \u03c4 (DerSimonian\u2013Laird)" });
        add(2, 630, 160, 2, new[] { "Calibrated estimate", "\u03bc removed from the point estimate,", "interval widened by \u03c4,", "Benjamini\u2013Hochberg across 18 tests" });

        add(3, 150, 160, 0, new[] { "Contrastive Shapley values", "of the form difference", "for age, sex, reporter,", "country and report year" });
        add(3, 340, 130, 1, new[] { "Each contribution referred", "to its own negative-control", "band (z, p)" });
        add(3, 500, 160, 0, new[] { "Sensitivity analyses", "leave-one-ingredient-out,", "cluster bootstrap,", "control-free re-estimation" });
        add(3, 690, 160, 2, new[] { "External validation", "Canada Vigilance, run once", "after development was closed" });

        using (var bmp = new Bitmap(W, H)) using (var g = Mk(bmp))
        using (var fT = new Font("Segoe UI Semibold", 24f)) using (var fB = new Font("Segoe UI", 17.5f))
        using (var fH = new Font("Segoe UI Semibold", 18.5f))
        {
            var fill = new[] { Color.White, Color.FromArgb(240, 245, 250), Color.FromArgb(246, 240, 232) };
            var edge = new[] { Color.FromArgb(150, 150, 150), Color.FromArgb(33, 102, 172), Color.FromArgb(179, 88, 6) };
            Str(g, "PedForm-X workflow", fT, Ink, 60, 46, StringAlignment.Near);
            for (int c = 0; c < 4; c++) Str(g, stages[c], fH, Mid, cx[c], 110, StringAlignment.Near);
            foreach (var b in boxes)
            {
                using (var br = new SolidBrush(fill[b.Style])) using (var pn = new Pen(edge[b.Style], b.Style == 0 ? 1.8f : 2.4f))
                using (var gp = Round(b.X, b.Y, b.W, b.H, 12)) { g.FillPath(br, gp); g.DrawPath(pn, gp); }
                float ty = b.Y + b.H / 2 - (b.L.Length - 1) * 13.5f;
                for (int i = 0; i < b.L.Length; i++) Str(g, b.L[i], fB, Ink, b.X + b.W / 2, ty + i * 27, StringAlignment.Center);
            }
            using (var pa = new Pen(Mid, 2.2f) { CustomEndCap = new AdjustableArrowCap(4.5f, 5f) })
            {
                for (int c = 0; c < 4; c++)
                {
                    var col = boxes.Where(b => Math.Abs(b.X - cx[c]) < 1).OrderBy(b => b.Y).ToList();
                    for (int i = 0; i + 1 < col.Count; i++)
                        g.DrawLine(pa, col[i].X + cw / 2, col[i].Y + col[i].H, col[i].X + cw / 2, col[i + 1].Y - 4);
                    if (c < 3) g.DrawLine(pa, cx[c] + cw, 300, cx[c + 1] - 6, 300);
                }
            }
            bmp.Save(outPng, ImageFormat.Png);
        }
    }
    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        p.AddArc(x, y, 2 * r, 2 * r, 180, 90); p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
        p.CloseFigure(); return p;
    }

    // ---------------------------------------------------------------- Figure 4: excipient profile
    // Form identity is carried by shape AND by lightness within one hue, so the panel survives
    // colour-vision deficiency and greyscale printing without relying on hue at all.
    public static void Excip(string csv, string outPng)
    {
        var line = File.ReadAllLines(csv);
        var head = line[0].Split(';');
        var val = new Dictionary<string, double[]>();
        var np = new Dictionary<string, int>();
        foreach (var l in line.Skip(1))
        {
            var a = l.Split(';'); np[a[0]] = int.Parse(a[1]);
            val[a[0]] = a.Skip(2).Select(x => double.Parse(x, IC)).ToArray();
        }
        // row order: the summary row, then the three sweetening classes, then the rest
        int[] col = { 7, 0, 1, 2, 3, 4, 5, 6 };
        string[] rowName = { "Any sweetening agent", "Intense sweetener", "Polyol", "Sugar",
                             "Preservative", "Solvent or surfactant", "Colourant", "Suspending agent" };
        string[] frm = { "Klasik kati", "Esnek kati", "Oral sivi", "Oral toz" };
        string[] frmEN = { "Conventional solid", "Flexible solid", "Oral liquid", "Oral powder" };
        var tone = new[] { Color.FromArgb(11, 46, 79), Color.FromArgb(27, 94, 158),
                           Color.FromArgb(95, 160, 216), Color.FromArgb(185, 214, 239) };

        int W = 1760, H = 1180;
        using (var bmp = new Bitmap(W, H)) using (var g = Mk(bmp))
        using (var fT = new Font("Segoe UI Semibold", 25f)) using (var fL = new Font("Segoe UI", 20f))
        using (var fS = new Font("Segoe UI", 18f)) using (var fD = new Font("Segoe UI Semibold", 20f))
        {
            float left = 470, right = W - 90, top = 210, rowH = 96, ms = 27;
            Str(g, "Declared excipient classes by dosage form", fT, Ink, 40, 42, StringAlignment.Near);
            Str(g, "Percentage of marketed oral products of the cohort's 187 active ingredients whose structured label data declare the class",
                fS, Mid, 40, 84, StringAlignment.Near);

            float bot = top + rowName.Length * rowH;
            using (var pf = new Pen(Faint, 2f)) using (var pm = new Pen(Mid, 2f))
            {
                for (int t = 0; t <= 4; t++)
                {
                    float x = left + (right - left) * t / 4f;
                    g.DrawLine(pf, x, top - 24, x, bot);
                    Str(g, (t * 25) + "%", fS, Mid, x, bot + 22, StringAlignment.Center);
                }
                g.DrawLine(pm, left, bot, right, bot);
                // separate the sweetening block from the rest
                g.DrawLine(pf, 40, top + 4 * rowH - 6, right, top + 4 * rowH - 6);
            }

            for (int r = 0; r < rowName.Length; r++)
            {
                float y = top + r * rowH + rowH / 2 - 14;
                Str(g, rowName[r], r < 4 ? fD : fL, Ink, left - 28, y, StringAlignment.Far);
                for (int k = 0; k < 4; k++)
                {
                    double v = val[frm[k]][col[r]];
                    float x = left + (float)(right - left) * (float)(v / 100.0);
                    Mark(g, k, x, y + 14, ms, tone[k]);
                }
            }

            // legend: shape + name + product count
            float ly = H - 98, lx = left - 28;
            Str(g, "Dosage form", fD, Ink, lx, ly - 14, StringAlignment.Far);
            for (int k = 0; k < 4; k++)
            {
                float x = lx + 40 + k * 310;
                Mark(g, k, x, ly, ms, tone[k]);
                Str(g, frmEN[k], fL, Ink, x + 26, ly - 14, StringAlignment.Near);
                Str(g, "n = " + np[frm[k]].ToString("N0", IC).Replace(",", "\u2009"), fS, Mid, x + 26, ly + 14, StringAlignment.Near);
            }
            Str(g, "Flavouring agents are not shown: they are proprietary and are not coded in the structured label field, so their use is not observable here.",
                fS, Mid, 40, H - 32, StringAlignment.Near);
            bmp.Save(outPng, ImageFormat.Png);
        }
    }
    static void Mark(Graphics g, int k, float x, float y, float s, Color c)
    {
        float h = s / 2;
        using (var br = new SolidBrush(c)) using (var pw = new Pen(Color.White, 2.5f))
        using (var pd = new Pen(Color.FromArgb(27, 94, 158), 3f))
        {
            if (k == 0) { g.FillEllipse(br, x - h, y - h, s, s); g.DrawEllipse(pw, x - h, y - h, s, s); }
            else if (k == 1) { g.FillRectangle(br, x - h, y - h, s, s); g.DrawRectangle(pw, x - h, y - h, s, s); }
            else if (k == 2)
            {
                var p = new PointF[] { new PointF(x, y - h - 2), new PointF(x + h + 2, y + h), new PointF(x - h - 2, y + h) };
                g.FillPolygon(br, p); g.DrawPolygon(pw, p);
            }
            else
            {
                var p = new PointF[] { new PointF(x, y - h - 3), new PointF(x + h + 3, y), new PointF(x, y + h + 3), new PointF(x - h - 3, y) };
                g.FillPolygon(br, p); g.DrawPolygon(pd, p);
            }
        }
    }

    // diverging blue - neutral - orange, colour-vision-safe
    static Color Div(double z)
    {
        double t = Math.Max(-1, Math.Min(1, z / 5.0));
        int[] neg = { 33, 102, 172 }, mid = { 244, 244, 244 }, pos = { 179, 88, 6 };
        double a = Math.Abs(t); int[] e = t < 0 ? neg : pos;
        return Color.FromArgb((int)(mid[0] + (e[0] - mid[0]) * a), (int)(mid[1] + (e[1] - mid[1]) * a), (int)(mid[2] + (e[2] - mid[2]) * a));
    }
}
