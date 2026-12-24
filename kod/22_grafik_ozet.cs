using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

// Graphical abstract for the EJPB submission.
// Elsevier asks for at least 531 x 1328 px (h x w), readable at 5 x 13 cm.
// Rendered at 2656 x 1000 so it stays sharp when scaled down to that box.
// Palette is the one already used by Figures 1-4: near-black ink, one blue
// and one warm accent, which stay distinguishable in greyscale and under
// the common colour vision deficiencies.
public static class GrafikOzet
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static readonly Color Ink = Color.FromArgb(26, 26, 26);
    static readonly Color Mid = Color.FromArgb(110, 110, 110);
    static readonly Color Faint = Color.FromArgb(205, 205, 205);
    static readonly Color Blue = Color.FromArgb(33, 102, 172);
    static readonly Color BlueFill = Color.FromArgb(226, 236, 246);
    static readonly Color Warm = Color.FromArgb(179, 88, 6);
    static readonly Color WarmFill = Color.FromArgb(250, 240, 228);
    static readonly Color Shade = Color.FromArgb(244, 244, 244);

    static void Str(Graphics g, string s, Font f, Color c, float x, float y, StringAlignment a)
    {
        using (var br = new SolidBrush(c))
        using (var sf = new StringFormat { Alignment = a, LineAlignment = StringAlignment.Center })
            g.DrawString(s, f, br, x, y, sf);
    }

    static void Box(Graphics g, float x, float y, float w, float h, Color fill, Color edge, float pw)
    {
        using (var br = new SolidBrush(fill)) g.FillRectangle(br, x, y, w, h);
        using (var pn = new Pen(edge, pw)) g.DrawRectangle(pn, x, y, w, h);
    }

    static void Arrow(Graphics g, float x1, float y, float x2, Color c, float w)
    {
        using (var pn = new Pen(c, w))
        {
            pn.EndCap = LineCap.Custom;
            pn.CustomEndCap = new AdjustableArrowCap(4.5f, 5.5f, true);
            g.DrawLine(pn, x1, y, x2, y);
        }
    }

    public static void Build(string outPng)
    {
        const int W = 2656, H = 1000;
        using (var bmp = new Bitmap(W, H))
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);

            using (var fH = new Font("Segoe UI Semibold", 31f))
            using (var fB = new Font("Segoe UI", 24f))
            using (var fS = new Font("Segoe UI", 21f))
            using (var fN = new Font("Segoe UI Semibold", 28f))
            using (var fBig = new Font("Segoe UI Semibold", 44f))
            using (var fTiny = new Font("Segoe UI", 19f))
            {
                // ======================================================== panel 1
                float x0 = 56, pw1 = 700;
                Str(g, "Compare forms within one ingredient", fH, Ink, x0, 72, StringAlignment.Near);
                Str(g, "Across drugs, dosage form is confounded by molecule.", fS, Mid, x0, 124, StringAlignment.Near);

                float cL = x0 + 165, cR = x0 + 535;      // centres of the two lower boxes
                Box(g, x0, 185, pw1, 92, Shade, Color.FromArgb(150, 150, 150), 2f);
                Str(g, "One active ingredient", fB, Ink, x0 + pw1 / 2, 231, StringAlignment.Center);

                using (var pn = new Pen(Faint, 2.4f))
                {
                    g.DrawLine(pn, x0 + pw1 / 2, 277, x0 + pw1 / 2, 315);
                    g.DrawLine(pn, cL, 315, cR, 315);
                    g.DrawLine(pn, cL, 315, cL, 355);
                    g.DrawLine(pn, cR, 315, cR, 355);
                }

                Box(g, x0, 355, 330, 180, Color.White, Color.FromArgb(150, 150, 150), 2.2f);
                Str(g, "Tablet or capsule", fB, Ink, cL, 420, StringAlignment.Center);
                Str(g, "reference", fS, Mid, cL, 466, StringAlignment.Center);

                Box(g, x0 + 370, 355, 330, 180, BlueFill, Blue, 2.6f);
                Str(g, "Child-oriented form", fB, Ink, cR, 404, StringAlignment.Center);
                Str(g, "chewable, orodispersible,", fS, Mid, cR, 450, StringAlignment.Center);
                Str(g, "liquid, powder", fS, Mid, cR, 484, StringAlignment.Center);

                Str(g, "Molecule, indication and class are held fixed by design.", fS, Ink, x0, 588, StringAlignment.Near);

                Box(g, x0, 640, pw1, 150, Color.FromArgb(249, 249, 249), Faint, 1.8f);
                float[] sx = { x0 + 118, x0 + 350, x0 + 582 };
                string[] sv = { "39 889", "187", "0\u201311 y" };
                string[] sl = { "reports", "ingredients", "FAERS" };
                for (int i = 0; i < 3; i++)
                {
                    Str(g, sv[i], fN, Ink, sx[i], 695, StringAlignment.Center);
                    Str(g, sl[i], fTiny, Mid, sx[i], 745, StringAlignment.Center);
                }

                Arrow(g, 776, 445, 896, Mid, 3.4f);

                // ======================================================== panel 2
                float x1 = 912;
                Str(g, "Calibrate against known truth", fH, Ink, x1, 72, StringAlignment.Near);
                Str(g, "PedForm-X combines four estimators", fS, Mid, x1, 124, StringAlignment.Near);

                string[] learner = { "Mantel\u2013Haenszel", "Fixed-effect logistic", "Fixed-effect boosting", "Within-ingredient IPTW" };
                for (int i = 0; i < 4; i++)
                {
                    float by = 185 + i * 78;
                    Box(g, x1, by, 410, 62, Color.White, Faint, 1.8f);
                    Str(g, learner[i], fS, Ink, x1 + 20, by + 31, StringAlignment.Near);
                }
                string[] note = { "weights chosen on", "synthetic problems", "with a known effect", "and a hidden confounder" };
                for (int i = 0; i < 4; i++)
                    Str(g, note[i], fTiny, Mid, x1 + 440, 252 + i * 34, StringAlignment.Near);

                Box(g, x1, 525, 700, 110, BlueFill, Blue, 2.4f);
                Str(g, "26 negative control outcomes", fB, Ink, x1 + 350, 562, StringAlignment.Center);
                Str(g, "re-centre each estimate and set its interval width", fS, Ink, x1 + 350, 604, StringAlignment.Center);

                Str(g, "Interval coverage under hidden confounding", fS, Ink, x1, 678, StringAlignment.Near);
                Box(g, x1, 712, 300, 118, Shade, Mid, 1.8f);
                Str(g, "individual learners", fTiny, Mid, x1 + 150, 748, StringAlignment.Center);
                Str(g, "57\u201387 %", fN, Ink, x1 + 150, 796, StringAlignment.Center);
                Arrow(g, x1 + 318, 771, x1 + 380, Ink, 3.2f);
                Box(g, x1 + 400, 712, 300, 118, BlueFill, Blue, 2.6f);
                Str(g, "PedForm-X", fTiny, Blue, x1 + 550, 748, StringAlignment.Center);
                Str(g, "100 %", fN, Blue, x1 + 550, 796, StringAlignment.Center);

                Arrow(g, 1632, 445, 1752, Mid, 3.4f);

                // ======================================================== panel 3
                float x2 = 1768;
                Str(g, "What the child-oriented forms report", fH, Ink, x2, 72, StringAlignment.Near);
                Str(g, "Palatability problems vs the tablet of the same drug", fS, Mid, x2, 124, StringAlignment.Near);

                float pl = x2 + 240, pr = W - 60;
                double lo = Math.Log(0.85), hi = Math.Log(15.0);
                Func<double, float> MX = v => pl + (float)((Math.Log(v) - lo) / (hi - lo)) * (pr - pl);

                double[] ticks = { 1, 2, 5, 10 };
                using (var pn = new Pen(Faint, 1.8f))
                    foreach (var t in ticks) if (t != 1) g.DrawLine(pn, MX(t), 200, MX(t), 450);
                using (var pn = new Pen(Mid, 2.8f)) g.DrawLine(pn, MX(1), 200, MX(1), 450);
                foreach (var t in ticks)
                    Str(g, t.ToString(IC), fS, Mid, MX(t), 478, StringAlignment.Center);
                Str(g, "Odds ratio (log scale)", fS, Ink, (pl + pr) / 2, 524, StringAlignment.Center);

                string[] rowName = { "Flexible solid", "Oral liquid" };
                double[] est = { 5.84, 3.50 }, rl = { 2.76, 1.48 }, rh = { 12.36, 8.31 };
                for (int i = 0; i < 2; i++)
                {
                    float ry = 275 + i * 120;
                    Str(g, rowName[i], fB, Ink, x2 + 215, ry, StringAlignment.Far);
                    using (var pn = new Pen(Blue, 4.2f))
                    {
                        g.DrawLine(pn, MX(rl[i]), ry, MX(rh[i]), ry);
                        g.DrawLine(pn, MX(rl[i]), ry - 14, MX(rl[i]), ry + 14);
                        g.DrawLine(pn, MX(rh[i]), ry - 14, MX(rh[i]), ry + 14);
                    }
                    using (var br = new SolidBrush(Blue)) g.FillRectangle(br, MX(est[i]) - 14, ry - 14, 28, 28);
                    Str(g, est[i].ToString("0.00", IC) + "\u00d7", fN, Ink, MX(est[i]), ry - 48, StringAlignment.Center);
                }

                Box(g, x2, 600, W - 60 - x2, 190, WarmFill, Warm, 2.6f);
                Str(g, "92 %", fBig, Warm, x2 + 130, 666, StringAlignment.Center);
                Str(g, "vs 1.9 % of tablets", fTiny, Warm, x2 + 130, 722, StringAlignment.Center);
                Str(g, "of flexible solids already declare", fS, Ink, x2 + 260, 650, StringAlignment.Near);
                Str(g, "an intense sweetener: the excess arises", fS, Ink, x2 + 260, 690, StringAlignment.Near);
                Str(g, "where taste masking is near-universal.", fS, Ink, x2 + 260, 730, StringAlignment.Near);

                // ======================================================== footer
                using (var pn = new Pen(Faint, 1.8f)) g.DrawLine(pn, 56, 878, W - 56, 878);
                Str(g, "PedForm-X \u00b7 within-ingredient dosage form contrasts in children aged 0\u201311, calibrated on 26 negative controls and validated once in Canada Vigilance",
                    fS, Mid, 56, 928, StringAlignment.Near);
            }

            bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
        }
        Console.WriteLine("yazildi: " + outPng);
    }
}
