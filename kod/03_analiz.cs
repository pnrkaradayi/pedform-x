// Preliminary analysis. Unit = one case; exposure = dosage form of the PRIMARY SUSPECT drug;
// outcome = any reaction term in a predefined problem domain.
// A) crude reporting odds ratio (ROR) of each form versus all other forms
// B) Mantel-Haenszel OR stratified by age group x reporter type x US/non-US x period
// C) WITHIN-DRUG Mantel-Haenszel OR: the same strata, additionally stratified by active ingredient
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class FaersAnalysis
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;

    // ---------- predefined problem domains ----------
    public static readonly Dictionary<string, string[]> Domains = new Dictionary<string, string[]> {
        { "TAT", new[] { "Product taste abnormal", "Product after taste", "Product odour abnormal", "Product palatability issue" } },
        // Specificity control for TAT. These are disorders of the patient's sense of taste, which a drug
        // can cause systemically; they are not properties of the product. Under the within-ingredient
        // design a systemic effect of the molecule must be the same in both forms, so this domain is
        // expected to show no form contrast. It is excluded from HERHANGI and is not one of the 18 tests.
        { "DISGEZI", new[] { "Dysgeusia", "Taste disorder", "Ageusia", "Hypogeusia", "Parageusia" } },
        { "YUTMA", new[] { "Product size issue", "Product shape issue", "Choking", "Choking sensation", "Foreign body in throat",
            "Foreign body in gastrointestinal tract", "Foreign body in respiratory tract", "Foreign body aspiration", "Sensation of foreign body", "Oesophageal obstruction" } },
        { "HAZIRLAMA", new[] { "Product preparation error", "Product preparation issue", "Intercepted product preparation error", "Product reconstitution quality issue",
            "Product reconstitution issue", "Product solubility abnormal" } },
        { "UYGULAMA", new[] { "Wrong technique in product usage process", "Wrong technique in drug usage process", "Wrong technique in device usage process",
            "Product administration error", "Drug administration error", "Incorrect route of product administration", "Incorrect route of drug administration",
            "Drug administered in wrong device", "Wrong device used", "Product administered at inappropriate site", "Drug administered at inappropriate site",
            "Device use error", "Device use issue", "Product use complaint", "Product administration interrupted", "Incorrect product formulation administered",
            "Incorrect dosage form administered", "Wrong dosage form" } },
        { "DOZ", new[] { "Incorrect dose administered", "Incorrect dosage administered", "Incorrect dose administered by device", "Incorrect dose administered by product",
            "Accidental overdose", "Accidental underdose", "Underdose", "Overdose", "Extra dose administered", "Wrong dose", "Medication overdose" } },
        { "URUN", new[] { "Product physical issue", "Product physical consistency issue", "Liquid product physical issue", "Product colour issue", "Product deposit",
            "Product residue present", "Product leakage", "Product container issue", "Product container seal issue", "Product closure issue", "Product dropper issue",
            "Product formulation issue", "Product adhesion issue", "Product dosage form issue", "Product coating issue", "Product contamination physical", "Product gel formation",
            "Product measured potency issue" } },
        { "CIHAZ", new[] { "Device leakage", "Device malfunction", "Device breakage", "Device failure", "Device defective", "Device issue", "Device occlusion",
            "Device mechanical issue", "Device delivery system issue", "Drug delivery system malfunction", "Drug delivery system issue", "Needle issue", "Syringe issue", "Drug dose omission by device" } },
        // sensitivity / control outcomes, NOT part of HERHANGI
        { "OGURME", new[] { "Retching" } },
        { "KONTROL", new[] { "Pyrexia", "Nasopharyngitis", "Upper respiratory tract infection", "Headache", "Cough", "Influenza", "Ear infection", "Rhinorrhoea" } }
    };
    static readonly Regex NotGiven = new Regex("^(Foetal|Fetal|Maternal|Paternal) exposure|^Exposure (via|during)|exposure (during|before) pregnancy|breast feeding|breast milk|^Drug exposure (during|before)|^Accidental exposure|^Accidental drug intake|^Accidental device", RegexOptions.IgnoreCase);
    static readonly Regex ViaMother = new Regex("transplacental|transmammary", RegexOptions.IgnoreCase);

    // ---------- dosage form grouping ----------
    public static string Form(string s, string route)
    {
        s = Regex.Replace(s.ToUpperInvariant(), "[^A-Z0-9]+", " ").Trim(); string r = route.ToUpperInvariant();
        if (s == "" || Regex.IsMatch(s, "^(UNKNOWN|UNSPECIFIED|OTHER|UNK|NOT SPECIFIED|NOT REPORTED|FORMULATION UNKNOWN|UNKNOWN FORMULATION|DOSAGE FORM UNKNOWN|NOT KNOWN)$")) return "";
        bool oral = r.Contains("ORAL") || r.Contains("OROMUCOSAL") || r.Contains("ENTERAL") && !r.Contains("PARENTERAL") || r.Contains("GASTR") || s.Contains("ORAL");
        bool par = Regex.IsMatch(r, "INTRAVEN|SUBCUTAN|INTRAMUSC|PARENTERAL|INTRATHEC|INTRADERM") || Regex.IsMatch(s, "INJ|INFUS|INTRAVEN|SUBCUT|INTRAMUSC");
        if (Regex.IsMatch(s, "PATCH|TRANSDERMAL|PLASTER")) return "Bant";
        if (Regex.IsMatch(s, "INHAL|NEBULI|AEROSOL|METERED|PRESSURI") || r.Contains("INHALATION") && !Regex.IsMatch(s, "TABLET|CAPSULE HARD$")) return "Inhaler";
        if (Regex.IsMatch(s, "NASAL|EYE|OPHTHAL|EAR DROP|OTIC|INTRAVITREAL|SUPPOSITOR|RECTAL|ENEMA|PESSAR|VAGINAL|DIALYSIS|IRRIGATION|IMPLANT|INTRAUTERINE") || Regex.IsMatch(r, "NASAL|OPHTHAL|RECTAL|AURICULAR|OTIC|INTRAOCULAR")) return "Diger";
        if (!oral && !s.Contains("INJ") && Regex.IsMatch(s, "CREAM|OINTMENT|\\bGEL\\b|LOTION|CUTANEOUS|TOPICAL|SHAMPOO|FOAM")) return "Diger";
        if (Regex.IsMatch(s, "SUBLINGUAL|BUCCAL|LOZENGE|OROMUCOSAL|MOUTHWASH|GUM")) return "Diger";
        if (!s.Contains("INJ") && !s.Contains("INFUS") && Regex.IsMatch(s, "CHEW|ORODISPERS|DISPERSIBLE|DISINTEG|\\bODT\\b|EFFERVESC|SOLUBLE TAB|ORAL FILM|ORALLY DIS|MELT") || Regex.IsMatch(s, "TABLETS? FOR ORAL|TABLETS? FOR SUSP")) return "Esnek kati";
        if (Regex.IsMatch(s, "CAPSULE|\\bCAPS?\\b|GELCAP|SOFTGEL|SPRINKLE")) return "Kapsul";
        if (Regex.IsMatch(s, "TABLET|\\bTABS?\\b|CAPLET|\\bPILLS?\\b")) return Regex.IsMatch(s, "PROLONG|EXTEND|SUSTAIN|MODIF|CONTROL|GASTRO|ENTERIC|DELAY|\\bXR\\b|\\bER\\b|\\bSR\\b") ? "Uzatilmis tablet" : "Tablet";
        if (Regex.IsMatch(s, "POWDER|GRANUL|SACHET|LYOPHIL|LYOPHYL|DRY SYRUP"))
        {
            if (par && !s.Contains("ORAL")) return "Enjeksiyon tozu";
            if (oral || Regex.IsMatch(s, "GRANUL|SACHET|DRY SYRUP")) return "Oral toz";
            return "?";
        }
        if (Regex.IsMatch(s, "SYRUP|ELIXIR|ORAL (SOL|SUSP|DROP|LIQ|EMUL)") || oral && !par && Regex.IsMatch(s, "SOLUTION|SUSPENSION|DROPS|LIQUID|EMULSION")) return "Oral sivi";
        if (par || Regex.IsMatch(s, "VIAL|\\bPEN\\b|PREFILLED|PRE FILLED|AMPOULE|SYRINGE|CARTRIDGE")) return "Enjeksiyon";
        return "?";
    }

    static readonly Regex Salt = new Regex("\\b(HYDROCHLORIDE|DIHYDROCHLORIDE|HYDROBROMIDE|SODIUM|DISODIUM|POTASSIUM|CALCIUM|MAGNESIUM|SULFATE|SULPHATE|PHOSPHATE|MALEATE|MESYLATE|DIMESYLATE|TARTRATE|SUCCINATE|FUMARATE|ACETATE|CITRATE|BESYLATE|TRIHYDRATE|DIHYDRATE|MONOHYDRATE|HEMIHYDRATE|HYDRATE|ANHYDROUS|PROXETIL|AXETIL|MEDOXOMIL|MOFETIL|TOSYLATE|NITRATE|PROPIONATE|FUROATE)\\b");
    static string Ingredient(string ai, string name)
    {
        string s = (ai != "" ? ai : name).ToUpperInvariant();
        s = Regex.Replace(s, "\\s+", " ").Trim(' ', '.');
        string t = Regex.Replace(Salt.Replace(s, ""), "\\s+", " ").Trim(' ', '.', ',', '\\'); t = string.Join("\\", t.Split('\\').Select(q => q.Trim()).Where(q => q != "").Distinct().OrderBy(q => q, StringComparer.Ordinal));
        return t == "" ? s : t;
    }

    public class Case { public string Id, Form, Drug, AgeG, Rep, Us, Per, Sex, RawForm, Route, Day; public int AgeY; public Dictionary<string, bool> Y = new Dictionary<string, bool>(); public string S { get { return AgeG + "|" + Rep + "|" + Us + "|" + Per; } } }

    public static readonly Dictionary<string, int> Audit = new Dictionary<string, int>();
    public static List<Case> Load(string dir, StringBuilder log, Dictionary<string, int> unmapped)
    {
        var rea = new Dictionary<string, List<string>>();
        foreach (var l in File.ReadLines(Path.Combine(dir, "reaksiyon.tsv")).Skip(1))
        { var a = l.Split('\t'); List<string> x; if (!rea.TryGetValue(a[0], out x)) rea[a[0]] = x = new List<string>(); x.Add(a[1]); }
        var ps = new Dictionary<string, string[]>(); var mother = new HashSet<string>();
        foreach (var l in File.ReadLines(Path.Combine(dir, "ilac.tsv")).Skip(1))
        { var a = l.Split('\t'); if (ViaMother.IsMatch(a[5])) mother.Add(a[0]); if (a[2] == "PS" && !ps.ContainsKey(a[0])) ps[a[0]] = a; }
        var map = new Dictionary<string, HashSet<string>>(); foreach (var d in Domains) map[d.Key] = new HashSet<string>(d.Value, StringComparer.OrdinalIgnoreCase);
        var list = new List<Case>(); Audit.Clear(); int noFormProb = 0; int n = 0, exM = 0, noForm = 0, noPs = 0, unk = 0, ageMiss = 0;
        foreach (var l in File.ReadLines(Path.Combine(dir, "vaka.tsv")).Skip(1))
        {
            var a = l.Split('\t'); n++; List<string> pts; if (!rea.TryGetValue(a[0], out pts)) pts = new List<string>();
            if (mother.Contains(a[0]) || pts.Any(p => NotGiven.IsMatch(p))) { exM++; continue; }
            string[] d; if (!ps.TryGetValue(a[0], out d)) { noPs++; continue; }
            string f = Form(d[6], d[5]);
            bool prob = pts.Any(p => map.Any(m => m.Key != "KONTROL" && m.Key != "OGURME" && m.Value.Contains(p)));
            if (f == "") { noForm++; if (prob) noFormProb++; continue; }
            { string k2 = f + ";" + d[6].ToUpperInvariant().Replace(';', ',') + ";" + d[5].Replace(';', ','); int c2; Audit.TryGetValue(k2, out c2); Audit[k2] = c2 + 1; }
            if (f == "?") { unk++; string k = d[6].ToUpperInvariant() + " / " + d[5]; int c; unmapped.TryGetValue(k, out c); unmapped[k] = c + 1; continue; }
            if (a[3] == "") { ageMiss++; continue; }
            double y = double.Parse(a[3], IC); int yr = int.Parse(a[2].Substring(0, 4));
            var o = new Case { Id = a[0], Form = f, Drug = Ingredient(d[4], d[3]), AgeG = y < 2 ? "0-1" : y < 6 ? "2-5" : "6-11", Rep = a[6] == "CN" ? "Yakin/tuketici" : a[6] == "" ? "Bilinmiyor" : "Saglik calisani",
                Us = a[7] == "US" ? "ABD" : "ABD disi", Per = yr < 2019 ? "2014-18" : yr < 2023 ? "2019-22" : "2023-26", Sex = a[5], RawForm = d[6], Route = d[5], Day = a[2], AgeY = (int)Math.Floor(y) };
            foreach (var m in map) o.Y[m.Key] = pts.Any(p => m.Value.Contains(p));
            o.Y["HERHANGI"] = o.Y.Any(v => v.Value && v.Key != "KONTROL" && v.Key != "OGURME" && v.Key != "DISGEZI");
            list.Add(o);
        }
        log.AppendLine("temiz vaka: " + n);
        log.AppendLine("  anne/emzirme yoluyla veya kazara maruziyet (cikarildi): " + exM);
        log.AppendLine("  birincil supheli ilaci yok: " + noPs + "; sekli bos/bilinmiyor: " + noForm + " (sorun bildirilen %" + (100.0 * noFormProb / Math.Max(1, noForm)).ToString("0.0", IC) + ")" + "; sekli gruplanamadi: " + unk + "; yasi yil olarak yok: " + ageMiss);
        log.AppendLine("  ANALIZE GIREN VAKA: " + list.Count);
        return list;
    }

    public struct Est { public double Or, Lo, Hi; public int A, N1, C, N0, Strata; }

    // Mantel-Haenszel OR with Robins-Breslow-Greenland variance
    public static Est MH(IEnumerable<Case> x, Func<Case, bool> exposed, string dom, Func<Case, string> stratum)
    {
        var t = new Dictionary<string, double[]>();
        foreach (var c in x)
        {
            double[] v; string s = stratum(c); if (!t.TryGetValue(s, out v)) t[s] = v = new double[4];
            v[exposed(c) ? (c.Y[dom] ? 0 : 1) : (c.Y[dom] ? 2 : 3)]++;
        }
        double R = 0, S = 0, PR = 0, PSQR = 0, QS = 0; var e = new Est();
        foreach (var v in t.Values)
        {
            double n = v.Sum(); if (v[0] + v[1] == 0 || v[2] + v[3] == 0) continue;
            e.A += (int)v[0]; e.N1 += (int)(v[0] + v[1]); e.C += (int)v[2]; e.N0 += (int)(v[2] + v[3]);
            if (v[0] + v[2] > 0) e.Strata++;
            double r = v[0] * v[3] / n, s = v[1] * v[2] / n, p = (v[0] + v[3]) / n, q = (v[1] + v[2]) / n;
            R += r; S += s; PR += p * r; PSQR += p * s + q * r; QS += q * s;
        }
        if (R > 0 && S > 0)
        {
            double se = Math.Sqrt(PR / (2 * R * R) + PSQR / (2 * R * S) + QS / (2 * S * S));
            e.Or = R / S; e.Lo = Math.Exp(Math.Log(e.Or) - 1.96 * se); e.Hi = Math.Exp(Math.Log(e.Or) + 1.96 * se);
        }
        else e.Or = e.Lo = e.Hi = double.NaN;
        return e;
    }

    static string F(double v) { return double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "0.00" : "0.0", IC); }
    static string FE(Est e) { return F(e.Or) + " (" + F(e.Lo) + "-" + F(e.Hi) + ")"; }

    public static string Run(string cleanDir, string outDir)
    {
        Directory.CreateDirectory(outDir); var log = new StringBuilder(); var un = new Dictionary<string, int>();
        var all = Load(cleanDir, log, un); var csv = new UTF8Encoding(true);
        File.WriteAllLines(Path.Combine(outDir, "gruplanamayan_sekiller.csv"), new[] { "sekil / yol;sayi" }.Concat(un.OrderByDescending(k => k.Value).Select(k => k.Key.Replace(';', ',') + ";" + k.Value)), csv);
        File.WriteAllLines(Path.Combine(outDir, "denetim_sekil_gruplama.csv"), new[] { "grup;ham_sekil;yol;sayi" }.Concat(Audit.OrderBy(k => k.Key.Split(';')[0]).ThenByDescending(k => k.Value).Select(k => k.Key + ";" + k.Value)), csv);
        var doms = Domains.Keys.Concat(new[] { "HERHANGI" }).ToArray();
        var forms = all.GroupBy(c => c.Form).OrderByDescending(g => g.Count()).Select(g => g.Key).ToArray();

        log.AppendLine("\n[1] SEKIL x SORUN: vaka sayisi (%)");
        log.AppendLine("sekil\tN\t" + string.Join("\t", doms));
        foreach (var f in forms) { var g = all.Where(c => c.Form == f).ToList(); log.AppendLine(f + "\t" + g.Count + "\t" + string.Join("\t", doms.Select(d => { int k = g.Count(c => c.Y[d]); return k + " (" + (100.0 * k / g.Count).ToString("0.0", IC) + ")"; }))); }
        log.AppendLine("TOPLAM\t" + all.Count + "\t" + string.Join("\t", doms.Select(d => all.Count(c => c.Y[d]).ToString())));
        foreach (var k in new Func<Case, string>[] { c => c.AgeG, c => c.Rep, c => c.Us, c => c.Per }) log.AppendLine(string.Join("; ", all.GroupBy(k).OrderBy(g => g.Key).Select(g => g.Key + "=" + g.Count())));

        var o1 = new List<string> { "sekil;sorun;vaka;sekil_N;ham_ROR;ham_alt;ham_ust;duz_OR;duz_alt;duz_ust" };
        log.AppendLine("\n[2] SEKIL digerlerine karsi, duzeltilmis MH OR (yas, raporlayan, ABD, donem) - yalniz vaka>=5");
        foreach (var d in doms) foreach (var f in forms)
        {
            var c0 = MH(all, c => c.Form == f, d, c => ""); var c1 = MH(all, c => c.Form == f, d, c => c.S);
            o1.Add(string.Join(";", new[] { f, d, c0.A.ToString(), c0.N1.ToString(), F(c0.Or), F(c0.Lo), F(c0.Hi), F(c1.Or), F(c1.Lo), F(c1.Hi) }));
            if (c0.A >= 5 && (c1.Lo > 1 || c1.Hi < 1)) log.AppendLine(d + "\t" + f + "\tn=" + c0.A + "\tham " + FE(c0) + "\tduz " + FE(c1));
        }
        File.WriteAllLines(Path.Combine(outDir, "tablo2_sekil_sorun.csv"), o1, csv);

        // feasibility: drugs with at least two forms with enough reports
        var byDrug = all.GroupBy(c => c.Drug).ToList();
        foreach (int min in new[] { 10, 20, 50 }) log.AppendLine("\n[3] en az iki sekli olan ilac (her sekilde >=" + min + " vaka): " + byDrug.Count(g => g.GroupBy(c => c.Form).Count(h => h.Count() >= min) >= 2));
        var o3 = new List<string> { "etken;toplam;" + string.Join(";", forms) + ";herhangi_sorun" };
        foreach (var g in byDrug.Where(g => g.GroupBy(c => c.Form).Count(h => h.Count() >= 10) >= 2).OrderByDescending(g => g.Count()))
            o3.Add(g.Key.Replace(';', ',') + ";" + g.Count() + ";" + string.Join(";", forms.Select(f => g.Count(c => c.Form == f))) + ";" + g.Count(c => c.Y["HERHANGI"]));
        File.WriteAllLines(Path.Combine(outDir, "tablo3_cok_sekilli_ilaclar.csv"), o3, csv);
        log.AppendLine("ilk 15: " + string.Join("; ", o3.Skip(1).Take(15).Select(s => { var p = s.Split(';'); return p[0] + " " + p[1]; })));

        // within-drug comparisons
        var solid = new[] { "Tablet", "Uzatilmis tablet", "Kapsul" };
        var pairs = new[] {
            new { Ad = "Oral sivi / klasik kati", X = new[] { "Oral sivi" }, Z = solid }, new { Ad = "Oral toz / klasik kati", X = new[] { "Oral toz" }, Z = solid },
            new { Ad = "Esnek kati / klasik kati", X = new[] { "Esnek kati" }, Z = solid }, new { Ad = "Oral sivi / esnek kati", X = new[] { "Oral sivi" }, Z = new[] { "Esnek kati" } },
            new { Ad = "Oral toz / oral sivi", X = new[] { "Oral toz" }, Z = new[] { "Oral sivi" } },
            new { Ad = "Kapsul / tablet", X = new[] { "Kapsul" }, Z = new[] { "Tablet", "Uzatilmis tablet" } },
            new { Ad = "Enjeksiyon tozu / hazir enjeksiyon", X = new[] { "Enjeksiyon tozu" }, Z = new[] { "Enjeksiyon" } } };
        var o4 = new List<string> { "karsilastirma;sorun;x_vaka;x_N;ref_vaka;ref_N;ilac_sayisi;OR_ilac_ici;alt;ust;bir_ilac_cikarilinca_min;bir_ilac_cikarilinca_max;en_etkili_ilac;bootstrap_alt;bootstrap_ust;yonu_artis_olan_ilac" };
        log.AppendLine("\n[4] AYNI ILAC ICINDE karsilastirma (ilac x yas x raporlayan x ABD x donem)");
        foreach (var p in pairs)
        {
            var sub = all.Where(c => p.X.Contains(c.Form) || p.Z.Contains(c.Form)).ToList();
            var ok = new HashSet<string>(sub.GroupBy(c => c.Drug).Where(g => g.Any(c => p.X.Contains(c.Form)) && g.Any(c => p.Z.Contains(c.Form))).Select(g => g.Key));
            sub = sub.Where(c => ok.Contains(c.Drug)).ToList();
            foreach (var d in doms)
            {
                Func<Case, bool> ex = c => p.X.Contains(c.Form); Func<Case, string> st = c => c.Drug + "|" + c.S;
                var e = MH(sub, ex, d, st); if (e.A + e.C < 5) continue;
                // strata are nested in drugs, so MH numerator/denominator sums are additive per drug
                var rs = new Dictionary<string, double[]>();
                foreach (var g in sub.GroupBy(st))
                {
                    double a0 = 0, b0 = 0, c0 = 0, d0 = 0; string dr = null;
                    foreach (var c in g) { dr = c.Drug; if (ex(c)) { if (c.Y[d]) a0++; else b0++; } else { if (c.Y[d]) c0++; else d0++; } }
                    double n = a0 + b0 + c0 + d0; if (a0 + b0 == 0 || c0 + d0 == 0) continue;
                    double[] v; if (!rs.TryGetValue(dr, out v)) rs[dr] = v = new double[2];
                    v[0] += a0 * d0 / n; v[1] += b0 * c0 / n;
                }
                var inf = rs.Where(k => k.Value[0] + k.Value[1] > 0).Select(k => k.Key).ToList();
                double RT = rs.Values.Sum(v => v[0]), ST = rs.Values.Sum(v => v[1]);
                double mn = double.NaN, mx = double.NaN, far = -1; string who = "";
                if (!double.IsNaN(e.Or)) foreach (var g in inf)
                {
                    double r1 = RT - rs[g][0], s1 = ST - rs[g][1]; if (r1 <= 1e-9 || s1 <= 1e-9) continue; double q = r1 / s1;
                    if (double.IsNaN(mn) || q < mn) mn = q; if (double.IsNaN(mx) || q > mx) mx = q;
                    double z = Math.Abs(Math.Log(q / e.Or)); if (z > far) { far = z; who = g; }
                }
                // drug-level (cluster) bootstrap: does the result hold if other drugs had been sampled?
                double bl = double.NaN, bh = double.NaN; int up = inf.Count(g => rs[g][0] > rs[g][1]);
                if (inf.Count >= 5 && !double.IsNaN(e.Or))
                {
                    var rnd = new Random(20261222); var bs = new List<double>();
                    for (int i = 0; i < 4000; i++)
                    {
                        double r1 = 0, s1 = 0; for (int j = 0; j < inf.Count; j++) { var v = rs[inf[rnd.Next(inf.Count)]]; r1 += v[0]; s1 += v[1]; }
                        bs.Add(s1 == 0 ? double.PositiveInfinity : r1 / s1);
                    }
                    bs.Sort(); bl = bs[100]; bh = bs[3899];
                }
                o4.Add(string.Join(";", new[] { p.Ad, d, e.A.ToString(), e.N1.ToString(), e.C.ToString(), e.N0.ToString(), inf.Count.ToString(), F(e.Or), F(e.Lo), F(e.Hi), F(mn), F(mx), who.Replace(';', ','), F(bl), F(bh), up.ToString() }));
                log.AppendLine(p.Ad + "\t" + d + "\t" + e.A + "/" + e.N1 + " vs " + e.C + "/" + e.N0 + "\tilac=" + inf.Count + "\tOR " + FE(e) + "\tbiri cikinca " + F(mn) + "-" + F(mx) + " [" + who + "]\tilac-bootstrap " + F(bl) + "-" + F(bh) + "\tartis " + up + "/" + inf.Count);
            }
        }
        File.WriteAllLines(Path.Combine(outDir, "tablo4_ayni_ilac_ici.csv"), o4, csv);
        File.WriteAllText(Path.Combine(outDir, "on_analiz_ciktisi.txt"), log.ToString(), csv);
        return log.ToString();
    }
}
