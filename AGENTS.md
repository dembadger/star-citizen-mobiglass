# Contribution workflow

Start each feature or fix on its own branch from current `main`. Commit to the feature branch and open a pull request targeting `main`. Keep follow-up changes for that feature on the same branch.

Opening or updating a PR runs the Windows telemetry harness. An approving GitHub review of the current revision starts a fresh test and builds the downloadable app and simulator. For same-repository branches, the workflow squash-merges after packaging and the simulator smoke test succeed and a reviewer with write access still approves. It then deletes the merged branch if its tip is unchanged.

Use the PR workflow for documentation and CI changes too. Leave approval to the reviewer. If the base changes during packaging, review the updated candidate and approve again.
