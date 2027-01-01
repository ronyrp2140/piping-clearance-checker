# PipingTools MTO/BOM regression tests

Run from the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File src\PipingTools\Tests\Run-Tests.ps1
```

Requires the existing VS 2022 Build Tools compiler and .NET Framework. No packages,
Autodesk assemblies, Navisworks process, model files, or installation are needed.
Artifacts stay in a new `build/PipingToolsTests/<guid>` directory. Nothing is deleted.

## Baseline provenance

Before changing MTO, `OriginalMtoTool.cs` (Opt + Build) and `OriginalBomTool.cs` (Build)
were extracted unchanged from commit `9570b30751b1ee3d25802b32e387e4a28fc97a3e`, apart
from class names and omission of UI code. The original and then-current methods
were compiled and executed against the fixture in `RegressionTests.cs`.
The initial `-CaptureBaseline` run passed 42 tests and wrote 41 golden CSV files.
This happened before adding MtoCore or replacing MtoTool.Build.

Normal runs compare **three** things: frozen original output, current production
Build output, and checked-in expected bytes. Return values and pipe totals are
also compared. Golden files retain UTF-8 BOM and CRLF through `.gitattributes`.
The explicit capture switch refuses to overwrite existing goldens; do not refresh
them to make a regression pass.

The runner extracts the current MTO Opt/Build and BOM Build verbatim for headless
compilation, excluding unrelated WinForms pages. It compiles the real `NwProps`,
`Aveva`, and `Csv`, plus the new MTO files. Navisworks objects come from the existing
LineWalker managed doubles; only progress is replaced with cancellable test progress.
`SpecBoreCheckTool.Num` is the unchanged one-line forwarding helper from LineTools.
The whole production source is separately checked by the suite build.

## Coverage

- All 32 combinations of PerLine, PipingOnly, BranchBore, CodeAsDesc, BoxLength.
- Every property selector, custom pipe/skip sets, alternate length divisor,
  empty/null file exclusions, custom file exclusion, and null SizeKey.
- Multiple lines, case-insensitive groups with first-seen labels, original
  case-sensitive line blocks, pipe-first/type/numeric-size/description sorting,
  subtotals, blank spacer rows, project summary, total pipe metres, empty input.
- Positive/invalid/zero/negative/missing lengths; implicit tubes; bounding-box
  metres; component bore and branch HBOR; SPRE root/leaf and PSPE fallback;
  unset/null-reference tokens, missing type/line/size/description; INSU and ATTA.
- UTF-8 BOM, Unicode, commas, quotes, semicolons, embedded CRLF, formula prefixes
  `=`, `+`, `@`, and unchanged legacy handling of minus signs and leading zeros.
- Cancellation at all 30 item boundaries, including the first; no new file and
  no overwrite of an existing file; original partial out-metres preserved.
- BOM grouping, missing values, optional numeric sums, property inheritance,
  ordering, total row and CSV escaping, without editing BomTool.
- A separate core-only executable compiles with **no Autodesk types or stubs**:
  filters, pipe quantities, source identity, snapshots, repeated occurrences,
  first labels, summary traceability, all 32 grouping subsets and family keys.

Expected results: **42 regression tests + 8 pure-core tests, 0 failures**.

The fixtures are fabricated managed objects, not real-model acceptance evidence.
Legacy MTO intentionally counts input occurrences. Component/scope deduplication
and ValveFittingCounter family policy belong to the later pane implementation.
