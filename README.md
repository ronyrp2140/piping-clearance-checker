# piping-clearance-checker

Checking clearances between pipes and nearby steel, equipment or other pipes in a 3D model is
usually done by measuring clashes one by one, and the result depends on who checks. 
piping-clearance-checker is a Navisworks add-in that checks piping clearances against editable
rules, lists the findings with filtering and comments, and compares revisions. It reports missing
data honestly instead of labelling estimated distances as exact.

## Features

- Choose a scope, map the model properties, review the editable clearance rules and run the check.
- Findings with filtering, numeric sorting, groups and comments.
- Revision comparison of findings.
- Selection, zoom, colour and hiding, with a Restore action.
- Progress and Cancel for long jobs.
- Unknown insulation, missing properties and unavailable geometry are reported as such.
- Box lower bounds are never labelled as exact distances.
- Export of findings.

## Requirements

- Windows x64
- Navisworks Manage 2027
- .NET Framework 4.8

## Install

1. Build on Windows with Navisworks installed.
2. Close Navisworks and run `src/ClearanceChecker.RKSH/Packaging/INSTALL.bat` from the built package.

## Use

1. Open a model.
2. Open **Piping Review > Clearance Checker**.
3. Choose the scope and check the property mapping.
4. Review the rules and press **F5**.
5. Review findings and export.

See [docs/user-guide.md](docs/user-guide.md). The supplied rules are editable examples, not project standards.

## How it works

```
model geometry + properties --> scope and mapping --> clearance rules --> findings --> review, comments, revision compare --> export
```

- `src/ClearanceChecker.Core`: rules, geometry, review and Excel output
- `src/ClearanceChecker.RKSH`: Navisworks access and pane
- `src/PipingTools`: shared piping framework

## Tests

CI checks that all referenced source files are present. Building needs Navisworks on Windows.

## Roadmap

- Rule sets saved per discipline
- Clearance report in PDF
- Heat map colouring by clearance

## Tech

C#, .NET Framework 4.8, WPF, DocumentFormat.OpenXml, Autodesk Navisworks API.

## License

MIT. See [LICENSE](LICENSE).
