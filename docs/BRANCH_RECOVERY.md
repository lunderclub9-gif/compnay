# COMPANY GUARD — Branch recovery notes

Date: 2026-12-12.

## Problem

The remote branch `feature/company-guard-m4` was advanced to the M5 tip
(`ccc1b9a`) during a push. As a result, pull requests #5 and #6 both
pointed at the same commit and both showed the full M1–M5 diff.

Remote state observed:

- `feature/company-guard-m3` → `ccc1b9a` (should be `6ff6860`)
- `feature/company-guard-m4` → `ccc1b9a` (should be `bf6207c`)
- `feature/company-guard-m5` → `ccc1b9a` (correct)

## What was preserved

No history was rewritten and no branch was deleted. All commits remain
reachable:

- M3 tip: `6ff6860746348ff3f01c00e0996cf9ca3a964141`
- M4 tip: `bf6207ccdf20f2120b8a07e59fece259f581dd98`
- M5 tip: `ccc1b9a64ffff551ce2293079f58058109f7a0b7`

Safe recovery branches were created without force-push:

- `feature/company-guard-m3-recovery` → `6ff6860` (+ CI test fix `f2bb6c8` on M4 recovery)
- `feature/company-guard-m4-recovery` → `f2bb6c8`

## Why PR #5 and #6 cannot be repaired in place

Moving an existing remote branch pointer backward is a non-fast-forward
update. That is equivalent to a force-push and is prohibited by the
project rules. GitHub pull requests cannot have their head branch changed
to an ancestor through the normal API without such an update.

## Current review guidance

- PR #5 and PR #6 still point at `ccc1b9a` and therefore include both
  M4 and M5 changes. Treat them as combined review only.
- Use `feature/company-guard-m3-recovery`, `feature/company-guard-m4-recovery`
  and `feature/company-guard-m5` for milestone-scoped review.
- Do not merge any branch into `main`.
