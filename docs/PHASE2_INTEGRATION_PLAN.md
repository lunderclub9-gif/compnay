# COMPANY GUARD V1.0 — Phase 2 Integration Plan

Owner: COMPANY GUARD
Repository: https://github.com/lunderclub9-gif/compnay
Integration branch: release/company-guard-v1.0-integration
Created from: sandbox tip b551801
Push result: pushed

## 1. Objective

Create one coherent V1.0 integration branch that contains all valid application work and packaging work, without merging obsolete or purely CI-only branches as source code.

## 2. Source branches

Include as code sources
- feature/company-guard-v1-complete
- feature/company-guard-v1-final-release

Already integrated in main
- release/v1-merge-validation and its CI packaging fixes

Skip as source branches
- temp/push-squashed
- feature/release-publish-v1-preview

## 3. Reason for skip

- temp/push-squashed is a squashed rewrite of the same WPF/Android form work already in v1-complete. Bringing it in separately would create duplicate history without adding new application behavior.
- feature/release-publish-v1-preview is a CI publishing workflow branch sitting on the merged main history. It contains CI workflow changes, not additional application features to integrate into the V1.0 code base.

## 4. Integration method

1. Keep main untouched.
2. Use the existing integration branch already pushed from this sandbox as the working base.
3. Rebase or merge the selected source branches in a way that keeps history readable.
4. Resolve conflicts manually where they appear.
5. Do not force-push.
6. Do not delete existing branches.
7. Do not rewrite public shared history that other branches already depend on.

Recommended sequence
- Start from main integration at b551801.
- Bring in the v1-complete application base.
- Bring in the final-release incremental fixes that are not duplicates.
- Verify the tree compiles under available tooling if possible.
- If compilation is not possible in this sandbox, prepare a clean merge history and document the validation that must be run on a Windows host with .NET SDK and an Android SDK host.

## 5. What the integrated branch must contain

- Windows desktop shell and screens
- Windows service and backend endpoints
- Android app source for implemented modules
- CI packaging workflows for Windows installer and Android APK
- Documentation updated to reflect the integrated state

## 6. What it must not contain

- Dead branches merged only to preserve them
- CI-only publish preview branch merged as application code
- Squashed duplicate form branch merged as a separate source of truth
- Any generated binaries, secrets, keystores or local runtime data

## 7. Validation after integration

- Verify branch topology: one clean tip, no duplicate feature sources.
- Verify the application and packaging tree is intact.
- Run the available automated checks on a host that has the required SDKs.
- Record which checks were run and which were blocked.

## 8. Next step

After integration, move to Phase 3 and implement the missing business modules required for V1.0.
