# Contribution workflow

Start each feature or fix on its own branch from current `main`. Commit to the feature branch and open a pull request targeting `main`. Keep follow-up changes for that feature on the same branch.

Opening or updating a PR runs the Windows telemetry harness. A review approving the current revision runs the harness again. For same-repository branches, the workflow checks the approval is still current, squash-merges after tests pass, and deletes the branch if its tip is unchanged.

Use the PR workflow for documentation and CI changes too. Leave approval to the reviewer. If the base changes during testing, review the updated candidate and approve again.

Publish Windows downloads on demand from Actions → Build → Run workflow. Use main for the latest merged build or select a feature branch for a hardware test. This workflow runs the integration harness before packaging the companion. The standalone simulator has its own repository and release workflow.

## Live telemetry findings

When a live capture changes our understanding of telemetry, record the game build, ship and observed transition. Add an MFD harness case when the companion relies on that behaviour. For findings that affect simulated output, open a linked change in [the standalone simulator](https://github.com/dembadger/star-citizen-telemetry-simulator) so the same scenario can be exercised without the game.
