// Matches our drugs to the BitterPredict training table, which carries structures but no drug names.
// Step 1 (offline): heavy-atom formula computed from SMILES on both sides -> candidate pairs.
// Step 2 (checked separately): candidate pairs are confirmed against PubChem CIDs, so a same-formula
// different-molecule pair cannot slip through.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class BitterMatch
{
    static readonly string[] Two = { "Cl", "Br", "Si", "Se", "Na", "Ca", "Mg", "Zn", "Fe", "Li", "Al", "As", "Sn", "Te" };

    // heavy-atom composition; hydrogens are ignored, so it does not depend on how the SMILES was written
    public static string Formula(string s, out int heavy)
    {
        var c = new SortedDictionary<string, int>(StringComparer.Ordinal); heavy = 0; s = s.Trim('\'', '"', ' ');
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch == '[')
            {
                int j = s.IndexOf(']', i); if (j < 0) { heavy = -1; return ""; } string inner = s.Substring(i + 1, j - i - 1); i = j;
                var m = Regex.Match(inner, "^[0-9]*([A-Z][a-z]?|se|as|[cnospb])"); if (!m.Success) continue; string el = m.Groups[1].Value;
                if (el == "H" || el == "D" || el == "T") continue; el = char.ToUpperInvariant(el[0]) + (el.Length > 1 ? el.Substring(1) : "");
                int n; c.TryGetValue(el, out n); c[el] = n + 1; heavy++; continue;
            }
            if (ch == '%') { i += 2; continue; }
            if (!char.IsLetter(ch)) continue;
            string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
            if (Two.Contains(two)) { int n; c.TryGetValue(two, out n); c[two] = n + 1; heavy++; i++; continue; }
            string e1 = ch.ToString();
            if ("BCNOFPSI".IndexOf(ch) >= 0 || "bcnosp".IndexOf(ch) >= 0)
            {
                string el = char.ToUpperInvariant(ch).ToString(); int n; c.TryGetValue(el, out n); c[el] = n + 1; heavy++; continue;
            }
            if (ch == 'H' || ch == 'h') continue;
            heavy = -1; return ""; // element we do not recognise
        }
        return string.Join("", c.Select(k => k.Key + k.Value));
    }

    static List<string[]> Csv(string f) { return File.ReadAllLines(f).Select(l => l.Split(';')).ToList(); }

    public static string Run(string molDir, string bitterDir, string outFile)
    {
        var log = new StringBuilder(); var sets = new[] { new { F = "PositiveSetInBitterDomain.csv", L = "aci", C = 0 }, new { F = "NegativeSetFlavosInBitterDomain.csv", L = "aci degil (aroma)", C = 0 },
            new { F = "NegativeSetSweetInBitterDomain.csv", L = "aci degil (tatli)", C = 0 }, new { F = "tastelessInBitterDomain.csv", L = "aci degil (tatsiz)", C = 0 } };
        var db = new Dictionary<string, List<string[]>>(); // formula -> rows {label, smiles, name}
        foreach (var s in sets)
        {
            var rows = Csv(Path.Combine(bitterDir, s.F)); int bad = 0, ok = 0;
            foreach (var r in rows.Skip(1))
            {
                if (r.Length <= s.C || r[s.C].Trim('\'', ' ') == "") continue; int h; string f = Formula(r[s.C], out h);
                if (h <= 0) { bad++; continue; } ok++;
                List<string[]> x; if (!db.TryGetValue(f, out x)) db[f] = x = new List<string[]>(); x.Add(new[] { s.L, r[s.C], r.Length > 1 ? r[1] : "" });
            }
            log.AppendLine(s.F + ": " + ok + " molekul okundu, " + bad + " okunamadi");
        }
        var ch = Csv(Path.Combine(molDir, "chembl.csv")); var head = ch[0].Select(h => h.Trim('"')).ToList(); int iAd = head.IndexOf("ad"), iSm = head.IndexOf("smiles");
        var o = new List<string> { "ilac;formul;agir_atom;etiket;eslesen_sayi;bitterdb_smiles;bizim_smiles" }; int hit = 0, uniq = 0, amb = 0;
        foreach (var r in ch.Skip(1))
        {
            if (r.Length <= Math.Max(iAd, iSm)) continue; string ad = r[iAd].Trim('"'), sm = r[iSm].Trim('"'); if (sm == "") continue;
            int h; string f = Formula(sm, out h); if (h <= 0) continue; List<string[]> m;
            if (!db.TryGetValue(f, out m)) continue; hit++;
            var lab = m.Select(x => x[0]).Distinct().ToList(); if (m.Count == 1) uniq++; else if (lab.Count > 1) amb++;
            o.Add(string.Join(";", new[] { ad, f, h.ToString(), string.Join("/", lab), m.Count.ToString(), m[0][1], sm }));
        }
        File.WriteAllLines(outFile, o, new UTF8Encoding(true));
        // every candidate row, so each can be confirmed against PubChem
        var all = new List<string> { "ilac;formul;etiket;bitterdb_ad;bitterdb_smiles" };
        foreach (var r in ch.Skip(1))
        {
            if (r.Length <= Math.Max(iAd, iSm)) continue; string ad = r[iAd].Trim('"'), sm = r[iSm].Trim('"'); if (sm == "") continue;
            int h; string f = Formula(sm, out h); if (h <= 0) continue; List<string[]> m; if (!db.TryGetValue(f, out m)) continue;
            foreach (var x in m) all.Add(string.Join(";", new[] { ad, f, x[0], x[2], x[1].Trim('\'', ' ') }));
        }
        File.WriteAllLines(Path.ChangeExtension(outFile, null) + "_adaylar.csv", all, new UTF8Encoding(true));
        log.AppendLine("dogrulanacak aday satir: " + (all.Count - 1) + ", ayri yapi: " + all.Skip(1).Select(x => x.Split(';')[4]).Distinct().Count());
        log.AppendLine("BitterPredict tablosunda ayri formul: " + db.Count);
        log.AppendLine("bizim ilaclardan formulu eslesen: " + hit + " (tek adayli " + uniq + ", celiskili etiketli " + amb + ")");
        foreach (var l in o.Skip(1)) { var a = l.Split(';'); log.AppendLine("   " + a[0] + " -> " + a[3] + " (" + a[1] + ", aday " + a[4] + ")"); }
        return log.ToString();
    }
}
