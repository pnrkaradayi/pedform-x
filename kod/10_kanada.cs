// Canada Vigilance extract -> the same three tables as the cleaned FAERS data (cases aged 0-11).
// Files are read straight from the zip; column positions follow the published data structure page and were checked against the rows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

public static class CanadaVigilance
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static readonly string[] Sep = { "\"$\"" };
    static string[] Split(string l) { if (l.Length < 2) return new string[0]; return l.Substring(1, l.Length - 2).Split(Sep, StringSplitOptions.None); }
    static string T(string s) { return Regex.Replace(s, "\\s+", " ").Trim(); }

    static void Each(string zip, string name, Action<string> f)
    {
        using (var z = ZipFile.OpenRead(zip)) using (var r = new StreamReader(new BufferedStream(z.Entries.First(e => e.Name == name).Open(), 1 << 20), Encoding.UTF8, false, 1 << 16))
        { string l; while ((l = r.ReadLine()) != null) f(l); }
    }
    static string ReportId(string l, int skip) // cheap access to the first or second field without splitting the row
    {
        int a = 1; if (l.Length < 4) return ""; for (int k = 0; k < skip; k++) { a = l.IndexOf("\"$\"", a, StringComparison.Ordinal); if (a < 0) return ""; a += 3; }
        int b = l.IndexOf('"', a); return b < 0 ? "" : l.Substring(a, b - a);
    }
    static double Age(string[] a)
    {
        double v; if (double.TryParse(a[12], NumberStyles.Any, IC, out v) && a[14] != "")
        {
            string u = a[14].ToUpperInvariant();
            double k = u.StartsWith("YEAR") ? 1 : u.StartsWith("MONTH") ? 12 : u.StartsWith("WEEK") ? 52.18 : u.StartsWith("DAY") ? 365.25 : u.StartsWith("HOUR") ? 8766 : u.StartsWith("MINUTE") ? 525960 : u.StartsWith("DECADE") ? 0.1 : 0;
            if (k > 0) return v / k;
        }
        return double.TryParse(a[13], NumberStyles.Any, IC, out v) ? v : -1;
    }
    static string Date(string s)
    {
        DateTime d; if (!DateTime.TryParseExact(s, "dd-MMM-yy", IC, DateTimeStyles.None, out d)) return "";
        if (d.Year > 2026) d = d.AddYears(-100); return d.ToString("yyyyMMdd");
    }

    // The extract lists every synonym and salt of an ingredient for each product. Reduce them to the names used in the FDA data.
    static readonly Regex Salt = new Regex("\\b(HYDROCHLORIDE|DIHYDROCHLORIDE|HCL|HYDROBROMIDE|SODIUM|DISODIUM|POTASSIUM|CALCIUM|MAGNESIUM|SULFATE|SULPHATE|PHOSPHATE|MALEATE|MESYLATE|DIMESYLATE|TARTRATE|SUCCINATE|FUMARATE|ACETATE|CITRATE|BESYLATE|TRIHYDRATE|DIHYDRATE|MONOHYDRATE|HEMIHYDRATE|HYDRATE|ANHYDROUS|PROXETIL|AXETIL|MEDOXOMIL|MOFETIL|TOSYLATE|NITRATE|PROPIONATE|FUROATE)\\b");
    static readonly Dictionary<string, string> Syn = new Dictionary<string, string> { { "PARACETAMOL", "ACETAMINOPHEN" }, { "CHLORPHENAMINE", "CHLORPHENIRAMINE" }, { "DEXCHLORPHENIRAMINE", "CHLORPHENIRAMINE" }, { "RIFAMPICIN", "RIFAMPIN" }, { "SALBUTAMOL", "ALBUTEROL" }, { "CICLOSPORIN", "CYCLOSPORINE" }, { "ACICLOVIR", "ACYCLOVIR" }, { "CEFALEXIN", "CEPHALEXIN" }, { "ACETYLSALICYLIC ACID", "ASPIRIN" }, { "CLAVULANATE", "CLAVULANIC ACID" }, { "MESALAZINE", "MESALAMINE" }, { "DIVALPROEX", "VALPROIC ACID" }, { "VALPROATE", "VALPROIC ACID" }, { "PHENOXYMETHYLPENICILLIN", "PENICILLIN V" }, { "DEXAMFETAMINE", "DEXTROAMPHETAMINE" }, { "AMFETAMINE", "AMPHETAMINE" } };
    static string Strip(string s) { string t = T(Salt.Replace(s, "")).Trim(' ', '.', ','); if (t == "") t = s; return Syn.ContainsKey(t) ? Syn[t] : t; }
    static Dictionary<string, int> Vocabulary(string fdaDir)
    {
        var v = new Dictionary<string, int>(); foreach (var l in File.ReadLines(Path.Combine(fdaDir, "ilac.tsv")).Skip(1)) { var a = l.Split('\t'); foreach (var s in a[4].ToUpperInvariant().Split('\\').Select(q => Strip(T(q))).Distinct()) { int c; v.TryGetValue(s, out c); v[s] = c + 1; } }
        return v.Where(k => k.Value >= 20 && k.Key != "").ToDictionary(k => k.Key, k => k.Value);
    }
    static string Canon(List<string> g, Dictionary<string, int> voc)
    {
        var s = g.Select(Strip).Distinct().ToList(); var keep = new List<string>();
        foreach (var x in s.Where(voc.ContainsKey).OrderByDescending(x => voc[x])) if (!keep.Any(k => x.StartsWith(k, StringComparison.Ordinal) || k.StartsWith(x, StringComparison.Ordinal) || k.Length >= 8 && x.Length >= 8 && k.Substring(0, 8) == x.Substring(0, 8))) keep.Add(x);
        return keep.Count > 0 ? string.Join("\\", keep.OrderBy(x => x, StringComparer.Ordinal)) : s.OrderBy(x => x.Length).First();
    }

    class Rep { public string Id, No, Date, Sex, Reporter, Type; public double Age; }

    public static string Run(string zip, string outDir, string fdaDir)
    {
        Directory.CreateDirectory(outDir); var voc = Vocabulary(fdaDir); var log = new StringBuilder(); int total = 0, bad = 0, noAge = 0;
        var kids = new Dictionary<string, Rep>(); var types = new Dictionary<string, int>(); var reps = new Dictionary<string, int>();
        var ing = new Dictionary<string, List<string>>(); var links = new List<string[]>();
        Parallel.Invoke(
            () => Each(zip, "reports.txt", l =>
            {
                total++; var a = Split(l); if (a.Length != 42) { bad++; return; }
                double y = Age(a); if (y < 0) { noAge++; return; } if (y >= 12) return;
                kids[a[0]] = new Rep { Id = a[0], No = a[1], Date = Date(a[3]), Age = y, Sex = a[10] == "Male" ? "M" : a[10] == "Female" ? "F" : "", Reporter = a[34], Type = a[7] };
            }),
            () => Each(zip, "drug_product_ingredients.txt", l =>
            {
                var a = Split(l); if (a.Length < 5) return; string s = T(Regex.Replace(a[4].ToUpperInvariant(), "\\([^)]*\\)", " ")); if (s == "") return;
                List<string> x; if (!ing.TryGetValue(a[1], out x)) ing[a[1]] = x = new List<string>(); if (!x.Contains(s)) x.Add(s);
            }),
            () => Each(zip, "report_links.txt", l => { if (l.Contains("\"Duplicate\"")) { var a = Split(l); if (a.Length >= 5) links.Add(new[] { a[1], a[4] }); } }));
        log.AppendLine("tum raporlar " + total + "; sutun sayisi bozuk " + bad + "; yasi yok " + noAge + "; 0-11 yas " + kids.Count);

        // duplicates: of two linked reports that are both in the set, keep the one with the higher (later) number
        var byNo = new Dictionary<string, string>(); foreach (var k in kids.Values) byNo[k.No] = k.Id; int dup = 0;
        foreach (var x in links) { string o; Rep r; if (kids.TryGetValue(x[0], out r) && byNo.TryGetValue(x[1], out o) && kids.ContainsKey(o) && string.CompareOrdinal(r.No, x[1]) < 0) { kids.Remove(x[0]); dup++; } }
        log.AppendLine("yinelenen olarak isaretli, cikarildi " + dup);

        var drugs = new Dictionary<string, List<string[]>>(); var reac = new Dictionary<string, HashSet<string>>(); int badD = 0, badR = 0;
        Parallel.Invoke(
            () => Each(zip, "report_drug.txt", l =>
            {
                string id = ReportId(l, 1); if (!kids.ContainsKey(id)) return; var a = Split(l); if (a.Length != 22) { badD++; return; }
                List<string[]> x; if (!drugs.TryGetValue(id, out x)) drugs[id] = x = new List<string[]>(); x.Add(a);
            }),
            () => Each(zip, "reactions.txt", l =>
            {
                string id = ReportId(l, 1); if (!kids.ContainsKey(id)) return; var a = Split(l); if (a.Length < 8) { badR++; return; }
                HashSet<string> x; if (!reac.TryGetValue(id, out x)) reac[id] = x = new HashSet<string>(); x.Add(T(a[5]));
            }));
        log.AppendLine("bozuk satir: ilac " + badD + ", reaksiyon " + badR);

        int noSus = 0, multi = 0, formOk = 0, formNo = 0; var fill = new SortedDictionary<string, int[]>(); var forms = new Dictionary<string, int>();
        using (var v = new StreamWriter(Path.Combine(outDir, "vaka.tsv"), false, new UTF8Encoding(false))) using (var d = new StreamWriter(Path.Combine(outDir, "ilac.tsv"), false, new UTF8Encoding(false)))
        using (var p = new StreamWriter(Path.Combine(outDir, "reaksiyon.tsv"), false, new UTF8Encoding(false)))
        {
            v.WriteLine("primaryid\tcaseid\tfda_dt\tyas\tyas_grubu\tcinsiyet\traporlayan\tulke\trapor_turu\tliteratur"); d.WriteLine("primaryid\tdrug_seq\trol\tilac_adi\tetken\tyol\tsekil\tdoz_metni\tdoz\tbirim"); p.WriteLine("primaryid\tpt");
            foreach (var k in kids.Values)
            {
                int q; types.TryGetValue(k.Type, out q); types[k.Type] = q + 1; reps.TryGetValue(k.Reporter, out q); reps[k.Reporter] = q + 1;
                List<string[]> x; if (!drugs.TryGetValue(k.Id, out x)) x = new List<string[]>(); if (k.Date == "") continue;
                x = x.OrderBy(a => long.Parse(a[0])).ToList(); var sus = x.Where(a => a[4] == "Suspect").ToList(); if (sus.Count == 0) noSus++; if (sus.Select(a => a[2]).Distinct().Count() > 1) multi++;
                string rep = k.Reporter == "" ? "" : Regex.IsMatch(k.Reporter, "Consumer|Non Health|Lawyer|Patient|Parent", RegexOptions.IgnoreCase) && !k.Reporter.StartsWith("Other health", StringComparison.OrdinalIgnoreCase) ? "CN" : "HP";
                v.WriteLine(string.Join("\t", new[] { k.Id, k.No, k.Date, k.Age.ToString("0.###", IC), "", k.Sex, rep, "CA", k.Type, "" })); int i = 0;
                foreach (var a in x)
                {
                    bool ps = sus.Count > 0 && a == sus[0]; List<string> g; string ai = ing.TryGetValue(a[2], out g) ? Canon(g, voc) : "";
                    string f = T(a[20]); if (Regex.IsMatch(f, "^NOT (SPECIFIED|APPLICABLE)|^UNKNOWN", RegexOptions.IgnoreCase)) f = "";
                    if (ps) { int[] n; string yy = k.Date.Substring(0, 4); if (!fill.TryGetValue(yy, out n)) fill[yy] = n = new int[2]; n[1]++; if (f != "") { n[0]++; formOk++; int c; forms.TryGetValue(f + " / " + a[6], out c); forms[f + " / " + a[6]] = c + 1; } else formNo++; }
                    d.WriteLine(string.Join("\t", new[] { k.Id, (++i).ToString(), ps ? "PS" : a[4] == "Suspect" ? "SS" : "C", T(a[3]), ai, T(a[6]), f, "", T(a[8]), a[9] == "Milligram" ? "MG" : a[9] == "Gram" ? "G" : T(a[9]) }));
                }
                HashSet<string> y; if (reac.TryGetValue(k.Id, out y)) foreach (var s in y) p.WriteLine(k.Id + "\t" + s);
            }
        }
        log.AppendLine("0-11 yas kalan vaka " + kids.Count + "; supheli ilaci yok " + noSus + "; birden cok supheli urun " + multi);
        log.AppendLine("ILAC SEKLI DOLU: " + formOk + " / " + (formOk + formNo) + " = %" + (100.0 * formOk / (formOk + formNo)).ToString("0.0", IC));
        log.AppendLine("yila gore dolu/toplam: " + string.Join("; ", fill.Where(z => string.CompareOrdinal(z.Key, "2005") >= 0).Select(z => z.Key + " " + z.Value[0] + "/" + z.Value[1])));
        log.AppendLine("rapor turu: " + string.Join("; ", types.OrderByDescending(z => z.Value).Take(8).Select(z => z.Key + "=" + z.Value)));
        log.AppendLine("raporlayan: " + string.Join("; ", reps.OrderByDescending(z => z.Value).Take(14).Select(z => z.Key + "=" + z.Value)));
        log.AppendLine("sekil/yol ilk 40: " + string.Join("; ", forms.OrderByDescending(z => z.Value).Take(40).Select(z => z.Key + "=" + z.Value)));
        File.WriteAllText(Path.Combine(outDir, "temizleme_ozeti.txt"), log.ToString(), new UTF8Encoding(true)); return log.ToString();
    }
}
