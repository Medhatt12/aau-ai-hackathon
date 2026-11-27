#!/usr/bin/env node
// Validates the GitHub Copilot multi-agent ecosystem configuration.
// Usage: node scripts/validate-agent-ecosystem.mjs   (exit code 1 on errors)
import { readFileSync, readdirSync, existsSync, statSync } from 'node:fs';
import { join, dirname, resolve, relative, basename, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];
const warnings = [];
const rel = (p) => relative(root, p).split(sep).join('/');
const err = (file, msg) => errors.push(`${rel(file)}: ${msg}`);
const warn = (file, msg) => warnings.push(`${rel(file)}: ${msg}`);

// Verified against VS Code / GitHub Copilot docs on 2026-11-27 (see docs/agents/invocation-guide.md).
const TOOL_ALIASES = new Set(['execute', 'read', 'edit', 'search', 'agent', 'web', 'todo', '*']);
const AGENT_KEYS = new Set(['name', 'description', 'tools', 'model', 'user-invocable', 'disable-model-invocation', 'target', 'skills', 'hooks', 'reasoning-effort', 'model-policy']);
const AGENT_KEYS_NOT_IN_COPILOT = new Set(['handoffs', 'agents', 'argument-hint', 'advancedOptions', 'infer']);
const SKILL_KEYS = new Set(['name', 'description', 'argument-hint', 'user-invocable', 'disable-model-invocation', 'context', 'license', 'compatibility', 'metadata', 'allowed-tools']);
const INSTRUCTION_KEYS = new Set(['name', 'description', 'applyTo', 'excludeAgent']);
const PROMPT_KEYS = new Set(['name', 'description', 'argument-hint', 'agent', 'model', 'tools']);
const SKILL_SECTIONS = ['Purpose', 'When to use', 'Prerequisites', 'Procedure', 'Engineering checklist', 'Common mistakes', 'Output contract', 'Verification', 'References'];
const STATUSES = new Set(['NOT_STARTED', 'IN_PROGRESS', 'READY_FOR_REVIEW', 'CHANGES_REQUIRED', 'VERIFIED', 'ACCEPTED', 'BLOCKED', 'DONE']);

const read = (p) => readFileSync(p, 'utf8').replace(/^\uFEFF/, '');
const listFiles = (dir, pred) => {
  if (!existsSync(dir)) return [];
  const out = [];
  for (const e of readdirSync(dir)) {
    const p = join(dir, e);
    if (statSync(p).isDirectory()) out.push(...listFiles(p, pred));
    else if (pred(p)) out.push(p);
  }
  return out;
};

function parseScalar(v) {
  v = v.trim();
  if (v === '') return '';
  if (v === 'true') return true;
  if (v === 'false') return false;
  if (v === 'null') return null;
  if (v.startsWith('[') && v.endsWith(']')) {
    return v.slice(1, -1).split(',').map((s) => s.trim()).filter(Boolean).map((s) => parseScalar(s));
  }
  if ((v.startsWith("'") && v.endsWith("'")) || (v.startsWith('"') && v.endsWith('"'))) return v.slice(1, -1);
  return v;
}

// Minimal YAML frontmatter parser: top-level scalars, inline arrays, block lists, nested maps (kept as raw).
function parseFrontmatter(file) {
  const text = read(file);
  const m = text.match(/^---\r?\n([\s\S]*?)\r?\n---\r?\n?/);
  if (!m) return { fm: null, body: text };
  const fm = {};
  let lastKey = null;
  for (const line of m[1].split(/\r?\n/)) {
    if (!line.trim() || line.trim().startsWith('#')) continue;
    const top = line.match(/^([A-Za-z][\w-]*):(.*)$/);
    if (top) {
      lastKey = top[1];
      fm[lastKey] = top[2].trim() === '' ? undefined : parseScalar(top[2]);
      continue;
    }
    const item = line.match(/^\s+-\s+(.*)$/);
    if (item && lastKey && (fm[lastKey] === undefined || Array.isArray(fm[lastKey]))) {
      fm[lastKey] = [...(fm[lastKey] ?? []), parseScalar(item[1])];
      continue;
    }
    if (/^\s+/.test(line) && lastKey) { fm[lastKey] = fm[lastKey] ?? '<nested>'; continue; }
    err(file, `unparseable frontmatter line: "${line}"`);
  }
  return { fm, body: text.slice(m[0].length) };
}

function checkKeys(file, fm, allowed, label) {
  for (const k of Object.keys(fm)) if (!allowed.has(k)) err(file, `unsupported ${label} frontmatter property "${k}"`);
}

// ---------- Agents ----------
const agentDir = join(root, '.github', 'agents');
const agentFiles = listFiles(agentDir, (p) => p.endsWith('.agent.md'));
const agents = new Map();
for (const f of agentFiles) {
  const { fm, body } = parseFrontmatter(f);
  if (!fm) { err(f, 'missing YAML frontmatter'); continue; }
  for (const k of Object.keys(fm)) {
    if (AGENT_KEYS_NOT_IN_COPILOT.has(k)) err(f, `property "${k}" is not supported by the Copilot harness`);
  }
  checkKeys(f, Object.fromEntries(Object.entries(fm).filter(([k]) => !AGENT_KEYS_NOT_IN_COPILOT.has(k))), AGENT_KEYS, 'agent');
  if (!fm.name) err(f, 'missing name');
  if (!fm.description) err(f, 'missing description (required by Copilot)');
  const stem = basename(f, '.agent.md');
  if (fm.name && fm.name !== stem) err(f, `name "${fm.name}" must equal file stem "${stem}"`);
  if (agents.has(fm.name)) err(f, `duplicate agent name "${fm.name}"`);
  if (fm.model) warn(f, 'explicit model configured; ensure the identifier is verified');
  const tools = fm.tools === undefined ? null : Array.isArray(fm.tools) ? fm.tools : [fm.tools];
  if (!tools) err(f, 'tools not specified (least privilege requires an explicit list)');
  else for (const t of tools) {
    if (TOOL_ALIASES.has(String(t).toLowerCase())) continue;
    if (String(t).includes('/')) warn(f, `namespaced tool "${t}" is environment-dependent (unverified)`);
    else err(f, `unknown tool alias "${t}"`);
  }
  if (tools && tools.includes('*')) err(f, 'unrestricted tools ("*") violate least privilege');
  for (const h of ['Mission', 'Responsibilities', 'Expertise', 'Ownership boundaries', 'Permitted actions', 'Prohibited actions', 'Required input', 'Expected output', 'Skills to use', 'Collaboration rules', 'Escalation rules', 'Quality requirements', 'Completion conditions']) {
    if (!new RegExp(`^##\\s+${h}`, 'm').test(body)) err(f, `missing section "## ${h}"`);
  }
  agents.set(fm.name, { file: f, fm, body, tools: tools ?? [] });
}

// Delegation graph: delegators must not be invocable as subagents -> depth <= 1, no cycles.
const delegators = [...agents.values()].filter((a) => a.tools.map((t) => String(t).toLowerCase()).includes('agent'));
for (const a of delegators) {
  if (a.fm['disable-model-invocation'] !== true) err(a.file, 'agent has the "agent" tool but can be invoked as a subagent (set disable-model-invocation: true) -> possible recursive/circular delegation');
}
if (delegators.length > 1) warn(agentDir, `more than one delegating agent: ${delegators.map((a) => a.fm.name).join(', ')}`);
const reviewer = agents.get('code-reviewer');
if (reviewer && reviewer.tools.includes('edit')) err(reviewer.file, 'reviewer must not have the edit tool');

// ---------- Skills ----------
const skillDir = join(root, '.github', 'skills');
const skills = new Map();
for (const d of existsSync(skillDir) ? readdirSync(skillDir) : []) {
  const dir = join(skillDir, d);
  if (!statSync(dir).isDirectory()) continue;
  const f = join(dir, 'SKILL.md');
  if (!existsSync(f)) { err(dir, 'skill folder without SKILL.md'); continue; }
  const { fm, body } = parseFrontmatter(f);
  if (!fm) { err(f, 'missing YAML frontmatter'); continue; }
  checkKeys(f, fm, SKILL_KEYS, 'skill');
  if (!fm.name) err(f, 'missing name');
  else {
    if (!/^[a-z0-9-]{1,64}$/.test(fm.name)) err(f, `invalid skill name "${fm.name}"`);
    if (fm.name !== d) err(f, `name "${fm.name}" must equal folder "${d}"`);
  }
  if (!fm.description) err(f, 'missing description');
  else {
    if (String(fm.description).length > 1024) err(f, 'description exceeds 1024 characters');
    if (!/use when/i.test(String(fm.description))) warn(f, 'description should state "Use when ..." triggers');
  }
  if (fm.context === 'fork') warn(f, 'context: fork is experimental and requires a non-default setting');
  for (const s of SKILL_SECTIONS) if (!new RegExp(`^##\\s+${s}`, 'm').test(body)) err(f, `missing section "## ${s}"`);
  skills.set(d, { file: f, fm, body });
}

// Skill references from agents ("Skills to use" section) and prompts.
const backticked = (text) => [...text.matchAll(/`([a-z0-9][a-z0-9-]*[a-z0-9])`/g)].map((m) => m[1]);
for (const a of agents.values()) {
  const sec = a.body.split(/^##\s+Skills to use/m)[1]?.split(/^##\s+/m)[0] ?? '';
  for (const s of backticked(sec)) if (!skills.has(s)) err(a.file, `references unknown skill "${s}"`);
}
// Agent references: backticked names that look like agents must exist.
const agentLike = /^(orchestrator|architect|[a-z]+(-[a-z]+)*-(owner|engineer|developer|designer|reviewer))$/;
const scanAgentRefs = (file, text) => {
  for (const n of backticked(text)) if (agentLike.test(n) && !agents.has(n) && !skills.has(n)) err(file, `references unknown agent "${n}"`);
};
for (const a of agents.values()) scanAgentRefs(a.file, a.body);
for (const s of skills.values()) scanAgentRefs(s.file, s.body);

// ---------- Instructions ----------
const instrFiles = listFiles(join(root, '.github', 'instructions'), (p) => p.endsWith('.instructions.md'));
for (const f of instrFiles) {
  const { fm } = parseFrontmatter(f);
  if (!fm) { err(f, 'missing YAML frontmatter'); continue; }
  checkKeys(f, fm, INSTRUCTION_KEYS, 'instructions');
  if (!fm.applyTo) err(f, 'missing applyTo glob');
  else for (const g of String(fm.applyTo).split(',').map((s) => s.trim())) {
    if (g.includes('\\')) err(f, `applyTo pattern "${g}" must use / separators`);
  }
}

// ---------- Prompts ----------
const promptFiles = listFiles(join(root, '.github', 'prompts'), (p) => p.endsWith('.prompt.md'));
for (const f of promptFiles) {
  const { fm, body } = parseFrontmatter(f);
  if (!fm) { err(f, 'missing YAML frontmatter'); continue; }
  checkKeys(f, fm, PROMPT_KEYS, 'prompt');
  if (fm.agent && !['ask', 'agent', 'plan'].includes(fm.agent) && !agents.has(fm.agent)) err(f, `agent "${fm.agent}" does not exist`);
  for (const n of backticked(body)) {
    if (agentLike.test(n)) { if (!agents.has(n)) err(f, `references unknown agent "${n}"`); }
    else if (/^[a-z]+(-[a-z]+)+$/.test(n) && !skills.has(n) && !n.startsWith('git') && !agents.has(n)) warn(f, `backticked "${n}" is neither a skill nor an agent`);
  }
}

// ---------- Hooks ----------
for (const f of listFiles(join(root, '.github', 'hooks'), (p) => p.endsWith('.json'))) {
  let cfg;
  try { cfg = JSON.parse(read(f)); } catch (e) { err(f, `invalid JSON: ${e.message}`); continue; }
  if (cfg.version !== 1) err(f, 'hook config version must be 1');
  for (const [event, entries] of Object.entries(cfg.hooks ?? {})) {
    if (!Array.isArray(entries)) { err(f, `hooks.${event} must be an array`); continue; }
    for (const e of entries) {
      if (e.matcher) { try { new RegExp(`^(?:${e.matcher})$`); } catch { err(f, `invalid matcher regex "${e.matcher}"`); } }
      for (const k of ['bash', 'powershell', 'command']) {
        const script = String(e[k] ?? '').match(/(\.github\/hooks\/[\w./-]+\.(?:sh|ps1|cjs|mjs|js|py))/);
        if (script && !existsSync(join(root, script[1]))) err(f, `${k} references missing script ${script[1]}`);
      }
    }
  }
}

// ---------- Markdown links ----------
const mdFiles = [
  join(root, '.github', 'copilot-instructions.md'),
  ...agentFiles, ...instrFiles, ...promptFiles,
  ...listFiles(skillDir, (p) => p.endsWith('.md')),
  ...listFiles(join(root, 'docs'), (p) => p.endsWith('.md')),
].filter(existsSync);
for (const f of mdFiles) {
  const text = read(f).replace(/```[\s\S]*?```/g, '').replace(/`[^`\n]*`/g, '');
  for (const m of text.matchAll(/\]\(([^)\s]+)\)/g)) {
    let target = m[1].replace(/^<|>$/g, '');
    if (/^(https?:|mailto:|#|vscode:)/.test(target) || target.includes('<')) continue;
    target = decodeURIComponent(target.split('#')[0]);
    if (!target) continue;
    if (!existsSync(resolve(dirname(f), target))) err(f, `broken link "${m[1]}"`);
  }
}

// ---------- Catalog coverage ----------
const catalog = (p) => (existsSync(p) ? read(p) : '');
const skillCatalog = catalog(join(root, 'docs', 'agents', 'skill-catalog.md'));
for (const s of skills.keys()) if (!skillCatalog.includes(`\`${s}\``)) err(join(root, 'docs', 'agents', 'skill-catalog.md'), `skill "${s}" not listed`);
const agentCatalog = catalog(join(root, 'docs', 'agents', 'agent-catalog.md'));
for (const a of agents.keys()) if (!agentCatalog.includes(`\`${a}\``)) err(join(root, 'docs', 'agents', 'agent-catalog.md'), `agent "${a}" not listed`);

// ---------- Delivery state ----------
const statePath = join(root, 'docs', 'delivery', 'CURRENT_STATE.md');
if (existsSync(statePath)) {
  const block = read(statePath).match(/```yaml\r?\n([\s\S]*?)```/);
  if (!block) err(statePath, 'missing fenced yaml state block');
  else {
    const status = block[1].match(/^status:\s*(\S+)/m)?.[1];
    if (!status || !STATUSES.has(status)) err(statePath, `invalid status "${status}"`);
    for (const key of ['current_iteration', 'active_feature', 'delivery_mode', 'profile', 'delegation_mode', 'last_updated', 'next_action']) {
      if (!new RegExp(`^${key}:`, 'm').test(block[1])) err(statePath, `state block missing "${key}"`);
    }
  }
}

// ---------- Report ----------
if (agents.size === 0) err(agentDir, 'no agents found');
if (skills.size === 0) err(skillDir, 'no skills found');
console.log(`Agents: ${agents.size}  Skills: ${skills.size}  Instructions: ${instrFiles.length}  Prompts: ${promptFiles.length}  Markdown files checked: ${mdFiles.length}`);
for (const w of warnings) console.log(`WARN  ${w}`);
for (const e of errors) console.log(`ERROR ${e}`);
console.log(errors.length ? `FAILED with ${errors.length} error(s), ${warnings.length} warning(s)` : `PASSED with ${warnings.length} warning(s)`);
process.exit(errors.length ? 1 : 0);
