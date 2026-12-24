// Builds the clean analysis set from the quarterly extracts:
// 1) keeps only the latest version of each case (looked up over ALL reports, any age)
// 2) drops cases FDA listed as deleted
// 3) flags probable duplicates (same event date, age, sex, country, suspect drugs and reactions)
// Output: vaka.tsv (one row per case), ilac.tsv (suspect drugs), reaksiyon.tsv
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

public static class FaersCleaner
{
    static IEnumerable<string> Lines(string p)
    {
        using (var r = new StreamReader(new GZipStream(File.OpenRead(p), CompressionMode.Decompress), Encoding.UTF8, false, 1 << 16))
        { string l; while ((l = r.ReadLine()) != null) yield return l; }
    }

    class Ver { public string Dt = ""; public long Pid; }

    // maxAge: exclusive upper age limit in years (12 = ages 0-11)
    public static string Run(string rawDir, string outDir, double maxAge)
    {
        var log = new StringBuilder();
        var files = Directory.GetFiles(rawDir, "*.tsv.gz").OrderBy(x => x).ToArray();
        log.AppendLine("ceyrek dosyasi: " + files.Length + " (" + Path.GetFileName(files[0]).Substring(0, 6) + " - " + Path.GetFileName(files[files.Length - 1]).Substring(0, 6) + ")");

        // pass 1: child case ids and deleted ids
        var latest = new Dictionary<long, Ver>(); var deleted = new HashSet<long>(); int raw = 0;
        foreach (var f in files) foreach (var l in Lines(f))
        {
            if (l[0] == 'X') deleted.Add(long.Parse(l.Substring(2)));
            else if (l[0] == 'R')
            {
                raw++; var a = l.Split('\t'); long c;
                if (long.TryParse(a[2], out c) && !latest.ContainsKey(c)) latest[c] = new Ver();
            }
            else if (l[0] == 'D') { }
        }
        log.AppendLine("ham rapor satiri (<18 yas, tum surumler): " + raw);
        log.AppendLine("tekil vaka no: " + latest.Count + "; FDA silinen listesi: " + deleted.Count);

        // pass 2: latest version of those cases among reports of any age
        foreach (var f in files) foreach (var l in Lines(f.Replace(".tsv.gz", ".idx.gz")))
        {
            int i = l.IndexOf('\t'), j = l.IndexOf('\t', i + 1); long c;
            if (!long.TryParse(l.Substring(0, i), out c)) continue;
            Ver v; if (!latest.TryGetValue(c, out v)) continue;
            long p = long.Parse(l.Substring(i + 1, j - i - 1)); string d = l.Substring(j + 1);
            int k = string.CompareOrdinal(d, v.Dt);
            if (k > 0 || (k == 0 && p > v.Pid)) { v.Dt = d; v.Pid = p; }
        }

        // pass 3: collect kept cases
        var rep = new Dictionary<long, string[]>(); var drug = new Dictionary<long, List<string[]>>(); var rea = new Dictionary<long, SortedSet<string>>();
        int del = 0, old = 0, ageOut = 0, ageGrpOnly = 0;
        foreach (var f in files)
        {
            var here = new HashSet<long>();
            foreach (var l in Lines(f))
            {
                if (l[0] == 'X') continue;
                var a = l.Split('\t'); long p = long.Parse(a[1]);
                if (l[0] == 'R')
                {
                    long c = long.Parse(a[2]);
                    if (rep.ContainsKey(p)) continue;
                    if (latest[c].Pid != p) { old++; continue; }
                    if (deleted.Contains(c)) { del++; continue; }
                    string y = a[20]; bool inAge;
                    if (y != "") inAge = double.Parse(y, CultureInfo.InvariantCulture) < maxAge;
                    else { inAge = maxAge >= 18 ? true : (a[8] == "N" || a[8] == "I" || a[8] == "C"); if (inAge) ageGrpOnly++; }
                    if (!inAge) { ageOut++; continue; }
                    rep[p] = a; here.Add(p); drug[p] = new List<string[]>(); rea[p] = new SortedSet<string>(StringComparer.Ordinal);
                }
                else if (here.Contains(p))
                {
                    if (l[0] == 'D') drug[p].Add(a); else rea[p].Add(a[2]);
                }
            }
        }
        log.AppendLine("eski surum atildi: " + old + "; FDA silmis: " + del + "; yas araligi disi: " + ageOut);
        log.AppendLine("kalan vaka: " + rep.Count + " (yalniz yas grubu bilinen: " + ageGrpOnly + ")");

        // probable duplicates across case numbers
        var seen = new Dictionary<string, long>(); var dup = new HashSet<long>();
        foreach (var p in rep.Keys.OrderBy(x => x))
        {
            var a = rep[p];
            if (a[19].Length < 8 || a[20] == "" || a[9] == "") continue; // needs full event date, age and sex
            var sus = string.Join("|", drug[p].Where(d => d[3] == "PS" || d[3] == "SS").Select(d => (d[5] != "" ? d[5] : d[4]).ToUpperInvariant()).Distinct().OrderBy(x => x, StringComparer.Ordinal));
            string key = a[19] + "#" + a[20] + "#" + a[9] + "#" + a[15] + "#" + sus + "#" + string.Join("|", rea[p]);
            if (seen.ContainsKey(key)) dup.Add(p); else seen[key] = p;
        }
        log.AppendLine("olasi tekrar (ayni olay tarihi, yas, cinsiyet, ulke, ilac, reaksiyon): " + dup.Count);

        Directory.CreateDirectory(outDir);
        var enc = new UTF8Encoding(false); int nd = 0, nform = 0, nc = 0, nr = 0;
        using (var w = new StreamWriter(Path.Combine(outDir, "vaka.tsv"), false, enc))
        using (var wd = new StreamWriter(Path.Combine(outDir, "ilac.tsv"), false, enc))
        using (var we = new StreamWriter(Path.Combine(outDir, "reaksiyon.tsv"), false, enc))
        {
            w.WriteLine("primaryid\tcaseid\tfda_dt\tyas\tyas_grubu\tcinsiyet\traporlayan\tulke\trapor_turu\tliteratur");
            wd.WriteLine("primaryid\tdrug_seq\trol\tilac_adi\tetken\tyol\tsekil\tdoz_metni\tdoz\tbirim");
            we.WriteLine("primaryid\tpt");
            foreach (var p in rep.Keys.OrderBy(x => x))
            {
                if (dup.Contains(p)) continue;
                var a = rep[p]; nc++;
                w.WriteLine(string.Join("\t", new[] { a[1], a[2], a[4], a[20], a[8], a[9], a[13], a[15] != "" ? a[15] : a[14], a[12], a[18] != "" ? "1" : "0" }));
                foreach (var d in drug[p]) if (d[3] == "PS" || d[3] == "SS") { nd++; if (d[7] != "") nform++; wd.WriteLine(string.Join("\t", d, 1, 10)); }
                foreach (var e in rea[p]) { nr++; we.WriteLine(a[1] + "\t" + e); }
            }
        }
        log.AppendLine("SON: vaka=" + nc + "; suphe edilen ilac satiri=" + nd + " (sekli dolu " + nform + "); reaksiyon=" + nr);
        File.WriteAllText(Path.Combine(outDir, "temizleme_ozeti.txt"), log.ToString(), new UTF8Encoding(true));
        return log.ToString();
    }
}
