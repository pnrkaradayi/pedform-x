# PedForm-X

Code and derived result tables for the study

**Calibrated hybrid learning with contrastive attribution for dosage form effects on medicine acceptability in young children**

Pınar Karadayı Ataş — Department of Software Engineering, Faculty of Engineering and Architecture, Istanbul Arel University

*Submitted to the European Journal of Pharmaceutics and Biopharmaceutics, special issue "Formulating Better Medicines for Children".*

---

## What this is

Spontaneous reporting systems record palatability, preparation, administration and dosing problems at a scale no acceptability trial can reach. Their standard disproportionality analysis, however, compares across drugs, so an apparent dosage form effect is confounded by which molecules happen to be marketed in which forms.

PedForm-X estimates dosage form contrasts **within a single active ingredient**, so molecule, indication and class are held fixed by design. It combines four estimators with weights chosen on synthetic problems whose true effect is known, and calibrates both the point estimate and the interval width against 26 negative control outcomes.

The analysis cohort is 39,889 FAERS reports in children aged 0–11, covering 187 active ingredients that are marketed both as a conventional tablet or capsule and as a child-oriented oral form.

## Layout

| Folder | Contents |
|---|---|
| `kod/` | The complete analysis code, numbered by stage |
| `tablolar/` | Dosage form mapping, MedDRA groupings, negative controls, excipient dictionary, product linkage, unmapped form strings |
| `sonuclar/` | All derived result tables and run logs |

## Source data

None of the raw data is redistributed here. All of it is public:

| Source | Publisher |
|---|---|
| FAERS quarterly ASCII files | US Food and Drug Administration |
| Canada Vigilance extracts | Health Canada |
| National Drug Code directory | openFDA, retrieved 22 December 2026 |
| Structured product labels | openFDA, retrieved 22 December 2026 |

`kod/01_indir.cs` downloads and extracts the FAERS quarters; the remaining stages run from what it produces.

## Running it

The analysis is written in C# 5, compiled at run time by Windows PowerShell. There are no external packages, no Python and no R. Scripts ending in `.ps1` are run directly.

Several files depend on classes defined in earlier ones and must be compiled together in a single `Add-Type` call. Each combination below was verified to compile. `$fw` is the .NET Framework directory, normally `C:\Windows\Microsoft.NET\Framework64\v4.0.30319`.

| Compile together | `-ReferencedAssemblies` |
|---|---|
| `01_indir.cs` | `System.Core`, `$fw\System.IO.Compression.dll`, `$fw\System.IO.Compression.FileSystem.dll` |
| `02_temizle.cs` | `System.Core` |
| `03_analiz.cs` | `System.Core` |
| `03` + `04_saglamlik.cs` | `System.Core` |
| `03` + `05_ozet_tablo.cs` | `System.Core` |
| `03` + `07_pilot_hibrit.cs` | `System.Core` |
| `03` + `08_ilac_listesi.cs` | `System.Core` |
| `03` + `10_kanada.cs` | `System.Core` |
| `03` + `07` + `11_molekul_dogrulama.cs` | `System.Core` |
| `12_xlsx_oku.cs` | `System.Core`, `$fw\System.Xml.dll`, `$fw\System.IO.Compression.dll`, `$fw\System.IO.Compression.FileSystem.dll` |
| `13_acilik_eslestir.cs` | `System.Core` |
| `03` + `07` + `15_pedformx2.cs` | `System.Core` |
| `03` + `07` + `15` + `16_makale_sekil.cs` | `System.Core`, `System.Drawing` |
| `03` + `07` + `18_yardimci_madde.cs` | `System.Core` |
| `03` + `07` + `20_genisletme.cs` | `System.Core` |
| `22_grafik_ozet.cs` | `System.Core`, `System.Drawing` |

So the main estimator is loaded as:

```powershell
Add-Type -Path @("kod\03_analiz.cs", "kod\07_pilot_hibrit.cs", "kod\15_pedformx2.cs") `
         -ReferencedAssemblies System.Core
```

## A note on language

The working language of the analysis is Turkish, so some comments and column headings are in Turkish. The dosage form groups are:

| In the code | In the paper |
|---|---|
| `Klasik kati` | Conventional solid (the reference) |
| `Esnek kati` | Flexible solid |
| `Oral sivi` | Oral liquid |
| `Oral toz` | Oral powder |

Outcome domains are listed with their English labels in `tablolar/meddra_pt_groupings.csv`.

## The three exported dictionaries

**`meddra_pt_groupings.csv`** — Six domains make up the 18 primary tests (six domains × three dosage form contrasts). `DISGEZI` is the specificity control reported in the Results and is deliberately not one of the 18. Two further groupings are defined in the code but unused in the reported analysis; they are included only so the code can be read against a complete listing.

**`negative_controls.csv`** — Twenty-eight control outcomes were specified in advance. Those below the minimum case count in the cohort were dropped, leaving the 26 that form the empirical null distribution.

**`excipient_class_dictionary.csv`** — Matching is on the declared ingredient strings of the structured product labels. A term is ignored when it names the product's own active ingredient, so that macrogol 3350 is not counted as an excipient of the macrogol product itself. Only the intense sweetener class is treated as evidence of deliberate taste masking.

## License

Everything here is released under [CC BY 4.0](LICENSE). The raw source data is public and is not redistributed; see the table above for its publishers.
