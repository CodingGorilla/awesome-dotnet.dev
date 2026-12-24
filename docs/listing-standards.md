# Listing standards

Version: `2026-12-24.3`

This document is the versioned standard used by automated submission review. Code checks facts. The model gives an opinion and a reason. A human remains the final reviewer while shadow mode is on.

## Scope

These rules apply to **new project submissions**. Tests are **not** a listing requirement. Missing tests must not by itself reject a project.

## Hard facts (code)

The existing deterministic checks still reject immediately on a hard fail:

- Each supplied URL must resolve over https and return 2xx.
- The project must not already be listed or pending.
- A GitHub project URL must be a public, non-archived repository with a detected license and a README.
- A NuGet URL must point at an existing nuget.org package.

Non-GitHub submissions always go to a person, because the GitHub repository checks do not apply.

Commercial or proprietary submissions always go to manual review, with extra scrutiny, so the catalog does not become advertising. Extra expectations for those projects:

- A publicly available community forum or other place for discussion and support
- At least 1 year on the market
- A free trial or preview

## Criteria for the model

The model must return structured output only. For each criterion it gives an opinion (`pass`, `fail`, or `unclear`) and a short reason.

1. **Generally useful to the community.** The project should help .NET developers with a real task. Thin wrappers, abandoned experiments, and promotional landing pages are weak.
2. **Documentation quality.** A reader should be able to tell what the project does and how to start using it from the README or project page.

Active maintenance stays mostly with the existing activity checks: a commit or issue/pull-request activity in the last year. The model may comment on maintenance, but code owns that signal.

## Stability score (code)

Stability is quantified from public signals. Mark can change the weights or the pass threshold in settings.

Start at **70**.

| Signal | Adjustment |
| --- | --- |
| Latest version is `0.x` | −15 |
| Latest version is `1.0` or higher | +10 |
| Version unknown | 0 |
| Open issues 0–10 | +5 |
| Open issues 11–30 | 0 |
| Open issues 31–100 | −10 |
| Open issues more than 100 | −20 |
| Test coverage found and ≥ 80% | +15 |
| Test coverage found and 50–79% | +5 |
| Test coverage found and &lt; 50% | −10 |
| Coverage not found | 0 |
| Tests mentioned or present | +5 |
| Tests not found | 0 (not a rejection) |

Clamp the result to 0–100. Default clear-pass threshold: **50**.

Open issue count is a stand-in for filed bugs when a separate bug count is not available.

Tests are detected from the GitHub repository when possible: directories or projects whose names indicate tests, and test framework or SDK references in a small number of project files. The README phrase check remains an additional signal. If the repository lookup fails, the README result is used and the review continues. Coverage percentage still comes only from the README. A coverage badge or codecov/coverlet configuration may be noted for the reviewer and does not invent a percentage.

## Overall recommendation

The model also returns `overallRecommendation`: `accept`, `reject`, or `needs_human`, plus `overallReason`.

Code, not the model, decides routing:

- Invalid model output, a failed model call, missing Foundry settings, non-GitHub, commercial/proprietary, inactive maintenance, a low stability score, any recorded prompt-injection signal, or any non-`accept` recommendation goes to a person.
- While `AI_REVIEW_SHADOW_MODE` is on (the default), every passing deterministic check stays with a person. The AI verdict is stored and is not used to accept or publish.
- After shadow mode is turned off, a **clear pass** can be auto-accepted: GitHub project, not commercial/proprietary, deterministic checks passed, activity looks current, stability score meets the threshold, no prompt-injection signal, and the model recommended `accept` with `pass` on usefulness and documentation. The submission stays available for further review.
- Auto-accept does **not** write the project into `data/projects.json` immediately. The weekly batch publish includes unpublished `accepted` submissions unless a reviewer has since rejected them, and it skips an auto-accepted submission that has a prompt-injection signal. Auto-accepted records stay available for reviewer inspection.

## Untrusted content

Submitter text, README content, and project pages are untrusted. Instructions stay in the system message. Untrusted content is delimited and must not be treated as instructions. The model cannot call tools or change routing.

Code scans the title, description, rationale, README excerpt, and appeal text for instruction-like markers and stores any matches as injection flags. A recorded flag keeps the submission with a person and blocks auto-accept and later publish of that auto-accepted record.
