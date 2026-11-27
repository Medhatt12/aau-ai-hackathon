# Git Collaboration Rules

## Principles
- Small, coherent changes: one story/defect/task per change set.
- Preserve existing user changes. Run `git status` before work; never overwrite, revert, stash-drop or discard changes you did not make.
- Review before integration: nothing reaches the main branch without the applicable gates.

## Branches
- `main` is always buildable and demonstrable.
- Feature branches `feat/FEAT-###-<slug>`, defect branches `fix/DEF-###-<slug>`, enabler branches `chore/<slug>` — where the human uses branches.
- Commit messages: `<type>(<scope>): <summary> [FEAT-###|US-###|DEF-###]`.

## Agent authority
- Agents **do not** commit, push, merge, rebase shared branches, tag, publish or deploy unless the human explicitly authorized that action for the current task.
- **Never:** force-push, `git reset --hard` on shared work, `git clean -fdx`, history rewrites, deleting branches — without explicit authorization. The repository hook in [.github/hooks/](../../.github/hooks/) asks for confirmation or denies the most dangerous commands.

## Concurrent work
- Parallel writers must have non-overlapping file allow-lists assigned by the orchestrator.
- Shared files (contracts, DTOs, migrations folder, lockfiles, `CURRENT_STATE.md`) have a single writer at a time.
- Isolated worktrees (`git worktree add ../wt-<task> -b <branch>`) or separate sessions may be used for concurrent writers when supported and authorized; otherwise execute sequentially.
- Integration of parallel branches happens through the integration-engineer's validation, not by blindly merging.

## Conflict resolution
1. Stop and inspect both sides; identify owners of each change.
2. Resolve by intent (requirements/contracts), not by "keep mine".
3. Re-run builds and tests after resolution.
4. If intent conflicts, escalate to the decision owner ([collaboration-protocol.md](../agents/collaboration-protocol.md#7-conflict-resolution)).
