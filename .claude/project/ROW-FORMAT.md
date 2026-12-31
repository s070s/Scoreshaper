# Row format

What `node .claude/project/tools/tasks.mjs import <Project> <rows.json>` and `split <Project> <parent_id> <rows.json>` read: a JSON array with one row per task. The tool fills everything else of the template. `split` sets `order` itself, so leave it out there.

```json
{
  "id": "<PREFIX>-<original id>", "title": "short actionable title", "order": 10,
  "objective": "specific, self-contained objective a fresh agent can act on",
  "status": "todo|doing|blocked|blocked_owner|done",
  "source_type": "user_request|repository_issue|specification|technical_design|other",
  "source_ref": "file + section/line or ID in the old list",
  "depends_on": ["<PREFIX>-..."], "blocked_by": ["<id or reference>"],
  "owner_required": false,
  "human": {"reason": "...", "action_required": "...", "resume_condition": "..."},
  "background": "only if the task needs more than project.json background",
  "files": [{"path": "repo-relative path that exists (or will be created: say so)", "purpose": "..."}],
  "components": ["class/module/scene names"],
  "fr": ["observable required behaviour", "..."],
  "nfr": [{"category": "performance", "description": "...", "target": "<= 16 ms or null", "verification_method": "benchmark"}],
  "br": ["domain rule that must stay true"],
  "in_scope": ["..."], "out_of_scope": ["..."], "technical": ["task-specific"], "additional": ["task-specific"],
  "guidance": ["facts, hints, suspects, steps from the source"],
  "ac": [{"description": "observable result (the old 'Done when')", "verification_method": "unit_test|integration_test|build|source_inspection|manual_verification", "requirement_ids": ["FR-001"]}],
  "commands": [{"command": "task-specific exact command", "purpose": "...", "required": true}],
  "allow_deletion": false, "allowed_packages": [],
  "done_date": "YYYY-MM-DD or null", "done_commit": "sha or null", "branch": null, "resume_note": null
}
```
- **IDs**: `<PREFIX>-<original id>` (keep the original ID so old references resolve). Make a new ID only for an item without one, e.g. `<PREFIX>-OWN-01`, `<PREFIX>-FIX-01`. Allowed characters: letters, digits, `.`, `-`, `_`. A combined item like "P18-25 + P18-32" becomes `BP-P18-25_P18-32`.
- **Order**: `order` = the real execution sequence (steps of 10). Done tasks keep their historic sequence first. Open tasks follow in the order the sources say to work them ("Path", "Next steps", batch order, D-rows). The tool puts `▶ RESUME HERE` before the first workable task. Check that it lands on the handoff's real next step; fix `order`/`depends_on`/`status` until it does.
- **Owner steps** (device checks, logins, publishing, store pages, decisions only the owner makes): `owner_required: true`, `status: "blocked_owner"`, with `human` filled in. If the work after it cannot start without it, list it in that work's `depends_on`.
- **Done tasks**: id, title, objective (what was done), status `done`, done_date/done_commit when the source gives them, `source_ref`. Other fields may be left out.
- **Open tasks** must be good enough to implement from the file alone:
  - FR from the item text;
  - AC from its "Done when";
  - files checked to exist;
  - guidance from its Facts or notes and the handoff's hints;
  - task-specific commands, e.g. the exact test filter.
  The project's default gate comes from project.json.
- **Audit backlogs**: one task per audit document or finding group, with the finding IDs in `fr` and `source_ref`. Not one task per finding.
- **Projects with nothing queued**: start with an owner task "<PREFIX>-OWN-NEXT: owner picks the next work". Then the known optional backlog as `todo` tasks that depend on it.
