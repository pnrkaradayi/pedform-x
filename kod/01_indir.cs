// Downloads the official FDA FAERS quarterly ASCII files (public, no key needed) and extracts reports
// for patients under 18. Output per quarter:
//   <q>.tsv.gz  tagged rows: R = report (DEMO), D = drug (DRUG), E = reaction (REAC), X = deleted case id
//   <q>.idx.gz  caseid, primaryid, fda_dt for EVERY report (any age), needed to find the latest case version
// Finished quarters are skipped on re-run. The zip is removed after a successful extraction.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;

public static class FaersExtractor
{
    static readonly object LogLock = new object();
    static string logFile;
    static readonly Encoding L1 = Encoding.GetEncoding(28591);

    static void Log(string s) { lock (LogLock) File.AppendAllText(logFile, DateTime.Now.ToString("HH:mm:ss") + " " + s + "\r\n"); }

    static string C(string s) { return s.Replace('\t', ' ').Trim(); }

    static StreamWriter Gz(string p) { return new StreamWriter(new GZipStream(File.Create(p), CompressionLevel.Fastest), new UTF8Encoding(false), 1 << 16); }

    // Age in years, or -1 when it cannot be computed.
    static double Years(string age, string cod)
    {
        double a;
        if (!double.TryParse(age, NumberStyles.Float, CultureInfo.InvariantCulture, out a) || a < 0) return -1;
        switch (cod)
        {
            case "DEC": return a * 10; case "YR": return a; case "MON": return a / 12.0;
            case "WK": return a / 52.18; case "DY": return a / 365.25; case "HR": return a / 8766.0;
            default: return -1;
        }
    }

    delegate void RowFn(string[] f);

    static void Read(ZipArchive z, string prefix, string[] cols, RowFn fn, string q)
    {
        ZipArchiveEntry e = null;
        foreach (var x in z.Entries)
        {
            string n = x.Name.ToUpperInvariant();
            if (n.StartsWith(prefix) && n.EndsWith(".TXT")) { e = x; break; }
        }
        if (e == null) throw new Exception("no " + prefix + " file");
        long rows = 0, bad = 0;
        using (var r = new StreamReader(e.Open(), L1, false, 1 << 16))
        {
            string[] h = r.ReadLine().ToLowerInvariant().Split('$');
            var ix = new int[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                ix[i] = Array.IndexOf(h, cols[i]);
                if (ix[i] < 0) throw new Exception(prefix + " column missing: " + cols[i]);
            }
            string line; var o = new string[cols.Length];
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                var f = line.Split('$');
                if (f.Length < h.Length) { bad++; continue; }
                for (int i = 0; i < ix.Length; i++) o[i] = C(f[ix[i]]);
                rows++; fn(o);
            }
        }
        if (rows == 0) throw new Exception(prefix + " is empty");
        if (bad > 0) Log(q + " " + prefix + " rows=" + rows + " malformed=" + bad);
    }

    static void Quarter(string q, string outDir, string tmpDir)
    {
        string done = Path.Combine(outDir, q + ".tsv.gz"), idx = Path.Combine(outDir, q + ".idx.gz");
        if (File.Exists(done) && File.Exists(idx)) { Log(q + " already present"); return; }
        string zip = Path.Combine(tmpDir, q + ".zip");
        var t0 = DateTime.Now;
        if (!File.Exists(zip))
        {
            string part = zip + ".part";
            for (int tries = 1; ; tries++)
            {
                try
                {
                    var rq = (HttpWebRequest)WebRequest.Create("https://fis.fda.gov/content/Exports/faers_ascii_" + q + ".zip");
                    rq.UserAgent = "research-script/1.0"; rq.Timeout = 60000; rq.ReadWriteTimeout = 120000;
                    using (var rs = rq.GetResponse()) using (var st = rs.GetResponseStream()) using (var fs = File.Create(part)) st.CopyTo(fs, 1 << 17);
                    using (var test = ZipFile.OpenRead(part)) { int n = test.Entries.Count; }
                    File.Move(part, zip); break;
                }
                catch (Exception ex)
                {
                    Log(q + " download try " + tries + ": " + ex.Message);
                    if (File.Exists(part)) File.Delete(part);
                    if (tries >= 3) throw;
                    Thread.Sleep(5000 * tries);
                }
            }
        }
        double mb = new FileInfo(zip).Length / 1048576.0; var t1 = DateTime.Now;
        int all = 0, kids = 0, drugs = 0, reacs = 0, dels = 0;
        var keep = new HashSet<string>();
        using (var z = ZipFile.OpenRead(zip))
        using (var w = Gz(done + ".part"))
        using (var wi = Gz(idx + ".part"))
        {
            Read(z, "DEMO", new[] { "primaryid", "caseid", "caseversion", "fda_dt", "init_fda_dt", "age", "age_cod", "age_grp", "sex", "wt", "wt_cod",
                "rept_cod", "occp_cod", "reporter_country", "occr_country", "mfr_num", "mfr_sndr", "lit_ref", "event_dt" }, delegate(string[] f)
            {
                all++;
                wi.Write(f[1] + "\t" + f[0] + "\t" + f[3] + "\n");
                double y = Years(f[5], f[6]);
                bool kid = y >= 0 ? y < 18 : (f[7] == "N" || f[7] == "I" || f[7] == "C" || f[7] == "T");
                if (!kid) return;
                kids++; keep.Add(f[0]);
                w.Write("R\t" + string.Join("\t", f) + "\t" + (y >= 0 ? y.ToString("0.####", CultureInfo.InvariantCulture) : "") + "\n");
            }, q);
            Read(z, "DRUG", new[] { "primaryid", "drug_seq", "role_cod", "drugname", "prod_ai", "route", "dose_form", "dose_vbm", "dose_amt", "dose_unit" }, delegate(string[] f)
            { if (keep.Contains(f[0])) { drugs++; w.Write("D\t" + string.Join("\t", f) + "\n"); } }, q);
            Read(z, "REAC", new[] { "primaryid", "pt" }, delegate(string[] f)
            { if (keep.Contains(f[0])) { reacs++; w.Write("E\t" + f[0] + "\t" + f[1] + "\n"); } }, q);
            foreach (var x in z.Entries)
            {
                if (x.FullName.ToUpperInvariant().IndexOf("DELETE") < 0 || !x.Name.ToUpperInvariant().EndsWith(".TXT")) continue;
                using (var r = new StreamReader(x.Open(), L1))
                {
                    string l;
                    while ((l = r.ReadLine()) != null) { l = l.Trim().Trim('$'); long id; if (long.TryParse(l, out id)) { dels++; w.Write("X\t" + id + "\n"); } }
                }
            }
        }
        File.Move(idx + ".part", idx); File.Move(done + ".part", done);
        File.Delete(zip);
        Log(string.Format(CultureInfo.InvariantCulture, "{0} OK zip={1:0}MB indirme={2:0}sn isleme={3:0}sn rapor={4} <18={5} ilac={6} reaksiyon={7} silinen={8}",
            q, mb, (t1 - t0).TotalSeconds, (DateTime.Now - t1).TotalSeconds, all, kids, drugs, reacs, dels));
    }

    public static string Run(string[] quarters, string outDir, string tmpDir, int workers)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit = 8;
        Directory.CreateDirectory(outDir); Directory.CreateDirectory(tmpDir);
        logFile = Path.Combine(outDir, "indirme_gunlugu.txt");
        var work = new ConcurrentQueue<string>(quarters);
        var ts = new List<Thread>();
        for (int k = 0; k < workers; k++)
        {
            var t = new Thread(delegate()
            {
                string q;
                while (work.TryDequeue(out q)) try { Quarter(q, outDir, tmpDir); } catch (Exception ex) { Log(q + " FAILED " + ex.Message); }
            });
            t.Start(); ts.Add(t);
        }
        foreach (var t in ts) t.Join();
        return File.ReadAllText(logFile);
    }
}
