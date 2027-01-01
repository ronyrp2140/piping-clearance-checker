# Clearance Checker 1.1.0.0

RKSH Piping Tools for Navisworks Manage 2027, Windows x64 / .NET Framework 4.8.

Open Piping Review > Clearance Checker. Choose a scope, map actual properties, review the editable piping clearance rules and press F5. Review findings with filtering, numeric sorting, groups, comments and revision comparison. Selection, zoom, colour and hiding have a Restore action. Long jobs have progress and Cancel. F1 opens the in-plugin Quick Start.

Read USER_GUIDE.md for every control, keyboard shortcut, missing-data rule, insulation/unit setting, revision safeguard and export workflow. CHANGELOG.md describes the usability review changes. VERIFICATION.json and verification/ contain measured test evidence; SHA256SUMS.csv verifies the package.

Optional installation: close Navisworks yourself, then run INSTALL.bat. It verifies checksums and refuses to overwrite an existing bundle. For an upgrade, close Navisworks, move the old ClearanceChecker.RKSH.bundle into a safe backup folder, then run the new installer. Keep the backup until the new version is verified. The installer never closes processes. No installer was run during development or verification.

Source geometry is tessellated. Unknown insulation, missing properties and unavailable geometry are reported honestly; box lower bounds are never labelled exact distances. The supplied rules and category aliases are editable examples, not project standards. Persistent revision matching requires unique native/source IDs; ambiguous IDs use explicitly limited unchanged-session matching.

GUI-only verification and independent real-piping accuracy gaps are recorded in the verification report. No Autodesk DLLs or sample models are redistributed. DocumentFormat.OpenXml 2.12.3 is supplied under its included MIT license. RKSH controls the product/shared-framework distribution terms. See OpenXml-LICENSE.txt and THIRD_PARTY_NOTICES.txt.
