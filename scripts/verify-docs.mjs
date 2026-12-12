#!/usr/bin/env node
// Zero-dependency documentation and repository-hygiene check. Run from the repository root:
//   node scripts/verify-docs.mjs
import fs from 'node:fs';
import path from 'node:path';

const root = process.cwd();
const problems = [];
const fail = message => problems.push(message);
const exists = rel => fs.existsSync(path.join(root, rel));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

const requiredFiles = [
  'README.md', 'LICENSE', 'CONTRIBUTING.md', 'CHANGELOG.md', 'AGENTS.md', '.gitignore', '.editorconfig', '.gitattributes', 'global.json',
  'Directory.Build.props', 'Directory.Packages.props', 'dotnet-tools.json', '.csharpierrc.json', '.csharpierignore',
  '.github/PULL_REQUEST_TEMPLATE.md', '.github/CODEOWNERS', '.github/workflows/ci.yml', '.github/workflows/deploy-azure.yml',
  '.github/ISSUE_TEMPLATE/config.yml', '.github/ISSUE_TEMPLATE/feature_request.yml', '.github/ISSUE_TEMPLATE/bug_report.yml',
  'logs/.gitkeep', 'logs/README.md',
  'docs/README.md', 'docs/architecture.md', 'docs/runbook.md', 'docs/azure-deployment.md', 'docs/database-schema.md', 'docs/mvc-development-guide.md', 'docs/feature-contracts.md', 'docs/roadmap.md',
  'docs/git-and-pr-guide.md', 'docs/frontend-ui-guide.md', 'docs/team-workflow.md', 'docs/qa-test-plan.md', 'docs/comp019-mapping.md', 'docs/decisions/README.md',
  'docs/decisions/0001-vertical-slice-architecture.md',
  'docs/decisions/0002-aspnet-core-identity-with-ef-core-sql-server.md',
  'docs/decisions/0003-net10-lts-bootstrap5-and-serilog-file-logging.md',
  'docs/decisions/0004-standard-mvc-folder-structure.md',
  'tests/CCIScovery.Tests/README.md',
];
for (const file of requiredFiles) if (!exists(file)) fail(`Missing required file: ${file}`);

function markdownFiles(dir) {
  const out = [];
  if (!exists(dir)) return out;
  for (const entry of fs.readdirSync(path.join(root, dir), { withFileTypes: true })) {
    const rel = `${dir}/${entry.name}`;
    if (entry.isDirectory()) out.push(...markdownFiles(rel));
    else if (entry.name.endsWith('.md')) out.push(rel);
  }
  return out;
}

const docs = [...markdownFiles('docs'), ...markdownFiles('src'), ...markdownFiles('tests'), ...markdownFiles('.github'), 'README.md', 'CONTRIBUTING.md', 'CHANGELOG.md', 'AGENTS.md', 'logs/README.md']
  .filter(file => exists(file));

// No leftover scaffold stubs or placeholder tokens.
for (const file of docs) {
  const text = read(file);
  if (/<!--\s*docs:stub/i.test(text)) fail(`${file}: contains a docs:stub marker`);
  if (/\{\{[A-Z_]+\}\}/.test(text)) fail(`${file}: contains an unfilled {{PLACEHOLDER}}`);
  if (/\bTODO\b|\bTBD\b/.test(text)) fail(`${file}: contains TODO/TBD`);
}

// Relative Markdown links and images must resolve (anchors and URLs are skipped).
const linkPattern = /!?\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g;
for (const file of docs) {
  const text = read(file).replace(/```[\s\S]*?```/g, '');
  for (const match of text.matchAll(linkPattern)) {
    const target = match[1];
    if (/^(https?:|mailto:|#)/i.test(target)) continue;
    const clean = decodeURIComponent(target.split('#')[0]);
    if (!clean) continue;
    const resolved = path.normalize(path.join(path.dirname(file), clean));
    if (resolved.startsWith('..') || !exists(resolved)) fail(`${file}: broken relative link -> ${target}`);
  }
}

// README structure rules from the readme-style guide.
if (exists('README.md')) {
  const lines = read('README.md').split(/\r?\n/);
  let fenced = false;
  const headings = [];
  lines.forEach((line, i) => {
    if (/^```/.test(line)) {
      const opening = !fenced;
      fenced = !fenced;
      const lang = line.slice(3).trim();
      if (opening && lang && lang !== lang.toLowerCase()) fail(`README.md:${i + 1}: code fence language must be lowercase`);
    }
    if (!fenced && /^#{1,6}\s/.test(line)) headings.push({ line: i, level: line.match(/^#+/)[0].length, text: line.replace(/^#+\s*/, '') });
  });
  const h1 = headings.filter(h => h.level === 1);
  if (h1.length !== 1) fail(`README.md: expected exactly 1 H1, found ${h1.length}`);

  const brLines = lines.map((l, i) => ({ l, i })).filter(({ l }) => l.trim() === '<br>');
  const inlineBr = lines.map((l, i) => ({ l, i })).filter(({ l }) => /<br\s*\/?>/i.test(l) && l.trim() !== '<br>');
  inlineBr.forEach(({ i }) => fail(`README.md:${i + 1}: inline <br> is not allowed`));
  for (const h of headings.filter(h => h.level === 2)) {
    const br = lines[h.line - 2];
    if (!(lines[h.line - 1].trim() === '' && br?.trim() === '<br>' && lines[h.line - 3]?.trim() === '')) {
      fail(`README.md:${h.line + 1}: H2 "${h.text}" must be preceded by a blank line, a standalone <br>, and a blank line`);
    }
    const sentenceCase = /^(Quick Start|Tech Stack)$/.test(h.text) || !/^[A-Z][a-z]*(\s+[A-Z])/.test(h.text);
    if (!sentenceCase) fail(`README.md:${h.line + 1}: H2 "${h.text}" must use sentence case`);
  }
  if (brLines.length !== headings.filter(h => h.level === 2).length) fail('README.md: number of standalone <br> lines must equal number of H2 headings');
  if (/logo=csharp/i.test(read('README.md'))) fail('README.md: logo=csharp has no Shields icon');
  if (/img\.shields\.io\/(github\/actions|github\/workflow|codecov|travis)/i.test(read('README.md'))) fail('README.md: CI, test and coverage badges are not allowed');
}

// CI and deployment workflows must pin actions by commit SHA, keep permissions minimal, and disable checkout credential persistence.
const workflowFiles = exists('.github/workflows')
  ? fs.readdirSync(path.join(root, '.github/workflows'))
      .filter(f => f.endsWith('.yml') || f.endsWith('.yaml'))
      .map(f => `.github/workflows/${f}`)
  : [];
for (const workflowFile of workflowFiles) {
  const wf = read(workflowFile);
  for (const m of wf.matchAll(/uses:\s*([^\s@]+)@([^\s#]+)/g)) {
    if (!/^[0-9a-f]{40}$/.test(m[2])) fail(`${workflowFile}: ${m[1]} must be pinned to a 40-character commit SHA`);
  }
  if (!/permissions:\s*\n\s+contents:\s*read/.test(wf)) fail(`${workflowFile}: top-level permissions must be contents: read`);
  const checkoutMatches = [...wf.matchAll(/^[ \t]*-?[ \t]*uses:\s*actions\/checkout@[^\r\n]*(?:\r?\n(?![ \t]*-\s)[^\r\n]*)*/gm)];
  for (const m of checkoutMatches) {
    if (!/\bpersist-credentials:\s*false\b/.test(m[0])) {
      fail(`${workflowFile}: actions/checkout must set persist-credentials: false`);
    }
  }
}

if (problems.length) {
  console.error(`Documentation check failed with ${problems.length} problem(s):`);
  for (const p of problems) console.error(` - ${p}`);
  process.exit(1);
}
console.log(`Documentation check passed: ${requiredFiles.length} required files, ${docs.length} Markdown files scanned.`);
