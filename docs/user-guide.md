# Clearance Checker 1.1.0.0 - designer and checker guide

## Daily workflow

1. Open a model in Navisworks Manage 2027. Open **Piping Review > Clearance Checker** (or Add-Ins > Clearance Checker).
2. In **1. Setup**, choose **Whole model**, **Current selection**, or **Saved selection set**. Current selection includes descendants. For a saved selection/search set, press **Refresh saved sets**, choose the named set and then select that scope. An empty selection never silently becomes the whole model.
3. Review the **Property mapping** table and **Rules**. The defaults are editable examples. Press **Scan model keys** to discover actual property keys from up to 3000 scoped geometry items and their parents. Select a mapping field, choose a key and press **Append key to selected field**. Keys are tried in order, separated by semicolons. Nothing is assigned just because its name looks like a pipe.
4. Check **Run options**, especially insulation and units. Press **Run / re-run (F5)**. The progress bar shows scanning, eligible triangle extraction and distance calculations. Cancel / Esc stops at the next safe boundary. The previous review and saved files are retained when a pane job is cancelled. Pair-limited reports are visibly partial.
5. In **2. Review results**, filter, sort and group the findings. Double-click or Enter on a current row zooms to the pair. Use Select pair, Colour pair or Hide others. Restore model view / Esc returns the captured colours, transparency, hiding, camera and selection. A new highlight restores the previous highlighted pair first. Restore before making other appearance edits.
6. Mark selected rows **Open**, **Investigating**, **To fix**, **Accepted** or **Closed**, and enter a comment. Use **Apply to selected**; multi-row edits show a confirmation. **Undo review** restores the last row edit, including its prior comment. Save review JSON / Ctrl+S to retain annotations across sessions.
7. Export XLSX / Ctrl+E. **Export filtered results only (all pages)** exports every matching row, including rows beyond the displayed page. Untick it to export the whole review. Existing files are backed up. Close Excel before replacing an open workbook.
8. After a model update, run again. Old model links and native-test creation are disabled when the scan becomes stale; existing rows can still be read and exported. A complete re-run compares against the previous review automatically. **Compare with...** previews a saved review as the next run's baseline. **Open review...** opens an offline review for annotations/filtering/export; it never guesses which current model items to select.

## Rules and scope

Each rule has enabled state, a unique ID, discipline/category/spec/size filters for both sides and a minimum clearance in mm. Rules are symmetric, so Pipe-Steel also checks Steel-Pipe. `*` means any value. A specific filter requires a known matching value. Size limits are inclusive; blank size limits impose no size restriction. Text matching ignores case.

Use **Add rule** for a fully initialized Pipe-to-Steel rule, **Duplicate rule** for a similar rule with a new ID, and **Remove rule** to remove a selected rule from setup. **Undo setup** restores setup before the last add/duplicate/remove/import/reset action. Invalid cells identify the rule and field to correct. Import validates and previews the preset before replacing setup; a bad preset cannot partially replace the table.

Overlapping rules use the highest required minimum once per unordered pair. Equal minima use rule ID order. Changing a rule ID starts a different review identity. Defaults are Pipe-Steel 100 mm, Pipe-Equipment 150 mm, Pipe-Pipe 50 mm and Pipe-Walkway 200 mm. They are examples rather than project standards. Default category aliases include structural framing/columns as Steel and Floors/Stairs as Walkway; adjust these to the project's actual walkway definitions.

## Mapping, identity and units

Mapping fields are discipline, category, spec, size, insulation and optional identity. Each key uses the suite's actual `Category|Property` display names. **Read properties from parent items too** supports exports that keep properties on a pipe/branch/element parent. Category aliases explicitly convert source values to your rule categories. Unknown categories stay unchanged and missing values stay blank. The advanced JSON tab is optional: Copy mapping to JSON shows the table; Apply JSON validates before replacing it.

All displayed distances and size limits are mm. Typed native length properties use document units. Explicit units such as `25 mm`, `0.05 m`, `2"`, `1 1/2"` take precedence over the plain numeric unit. The size and insulation rows can use different plain numeric units. `DN 80` is read as 80 mm. Numeric size filters compare the mapped nominal number converted to mm; a bare inch value is converted by 25.4, without guessing an NPS-to-DN schedule or actual pipe outside diameter. Ambiguous/unparseable values remain blank.

Native instance GUIDs are preferred for revision identity. If absent, actual configured source identity properties are scoped to the source model. Defaults try Element ID/unique ID and AVEVA NAME keys. Only identities unique among scanned items are used for persistent matching. A parent ID shared by multiple geometry items is not treated as a unique part ID.

Missing/ambiguous source IDs use labelled **session-only** identities while the same open scene remains unchanged. This preserves notes on repeated F5 checks in that pane. Scene changes or reopening the pane invalidate session-only matching; it cannot establish cross-revision resolution. Configure a unique source ID for reliable matching across revisions and restarts. Source identity values are hashed in review keys; local item paths are kept separately for current selection.

## Insulation, distance and coverage

Required bare-surface distance = rule minimum + both mapped insulation thicknesses. Check **Model geometry already includes insulation** when geometry already represents the insulated outside surface, so the allowance is not added twice. Missing Pipe or Equipment insulation makes findings **Potential**, with required distance described as a known minimum. Enter/map explicit zero for a known bare pipe or equipment item. Mapped positive thicknesses on other categories are also included. No thickness is invented.

The spatial box index rejects distant or ineligible pairs before COM fragments are read. Transformed world triangles provide the distance; closed-solid containment is checked where Navisworks marks geometry solid. The source tessellation determines precision. Missing/mixed primitives, extraction failures, world-box mismatch, per-item cap and total triangle budget use an explicit box lower bound. Their measured-distance cells stay blank and findings remain Potential.

A finding requires `measured + tolerance < required`. **Contact** means measured distance is within tolerance. **Violation** means a positive measured gap is too small. **Potential** needs inspection because geometry or insulation is uncertain. Shortfall is required minus measured, and is blank when there is no measured distance.

The summary/export records unavailable triangles, prefilter-excluded items, missing category/spec/size/discipline and unknown Pipe/Equipment insulation. If no rule matches, the pane directs you to scan properties and review aliases/filters. Zero results with missing coverage is not a model-wide clearance certificate. Connected pipe fittings may legitimately be Contact; choose project rules/scope accordingly.

## Review, grouping and revision comparison

Search covers both item names/paths, rule, comment and geometry note. Press Apply filters or Enter in Search. Filter by severity, review status and revision state. **Current** shows only this run; **All** includes absent baseline rows. Group by rule, severity, review status or revision state and select a group in the count list. Group counts refresh after runs and edits; a disappeared group falls back to All. Clear filters restores current results. Distances sort numerically and unknown distances stay last. Headings with a supported sort route to the Sort selector. Only 500 rows are drawn per page; Previous/Next page and F8 help navigate large reports.

Review statuses belong to the checker and do not change Clash Detective result statuses. Changed measurements, requirements, geometry method or criteria reopen previously Accepted/Closed findings as **Needs recheck**; comments remain. Review JSON stores findings, comments, criteria, scope, coverage and comparison context.

Revision states are New, Unchanged, Changed, Reopened, Resolved, Not checked, Identity unavailable or Criteria/scope changed. A finding can become **Resolved** only after complete comparable checks with matching scope/criteria, usable pair identities, both current items still checked by that rule and adequate known properties/insulation. A missing/removed/unavailable item or incompatible/partial run remains **Not checked**. Absent rows cannot select guessed replacement items.

The detail area and Excel show previous/current measured distance, measured change, previous/current required distance and required change. Negative measured change means the gap decreased. Resolve/review decisions remain distinct: a manual Closed mark is not proof of adequate measured clearance.

## Native clearance tests

After a complete check, choose **Preview Clash tests...**. The grid shows every planned rule, actual A/B selection counts, native threshold and missing-insulation flag before any model change. Back / Enter / Esc returns safely. Explicitly choose Create tests to proceed. Creation has progress and cancellation between tests. If cancelled, already-created tests remain, and the pane reports how many; existing tests remain unchanged.

Tests use the last scanned scope, current rules, actual matched ModelItems and separate insulation-thickness buckets. Native threshold = rule minimum + both applicable insulation allowances - tolerance, converted to document units. Nonpositive thresholds/empty/self-only selections create no test. Pair and 1000-test caps prevent accidental enormous plans. Missing/changed properties require another check. Run new tests in Clash Detective and save the document yourself. Native solid/grouping semantics differ from triangle item-pair reports, so native and pane result counts can differ.

## Files, remembering and keyboard

Setup, scope, chosen saved-set identity, filter/sort/group preferences and export mode are remembered on a successful run and pane close; Remember setup / Ctrl+S in Setup saves explicitly. Invalid setup is not saved over the last valid settings. Settings live under `%LOCALAPPDATA%\RKSH\ClearanceChecker`. Save review stores the review wherever you choose; Open review works offline. Presets remain portable JSON schema 1 and reviews use their own schema 1. Previous files receive uniquely named backups.

The workbook has Clearances, Rules, Run and Review summary sheets, frozen headings, filter controls, numeric mm cells, annotations, revision evidence and coverage/settings provenance. It is validated before publication. Formula-like strings remain text and unknown values remain blank. Cancelling export/save keeps the previous file. For a locked file, close Excel/other readers or choose another filename. For a long path, choose a shorter folder/filename. For access errors, choose a writable folder.

| Key | Action |
|---|---|
| F1 | Quick Start / Help |
| F5 or Ctrl+Enter | Run / re-run |
| Esc | Cancel a job; otherwise restore model view on Review tab |
| Ctrl+S | Remember setup, or save review on Review tab |
| Ctrl+E | Export Excel |
| Ctrl+F | Focus result search |
| Enter / double-click on result | Zoom current pair |
| F8 | Next result/page |
| Tab / arrow keys | Navigate controls, choices and grid cells |

GUI docking, rendering, interactive file dialogs and native preview clicks still need an interactive GUI check. Hidden native tests verify production pane construction, keyboard Help, tooltip presence, saved-set resolution, underlying selection/colour/visibility restoration, review persistence, annotated Excel and native test data. No independently known real-piping clearance/insulation reference was available; review your mapping and example limits against project data.
