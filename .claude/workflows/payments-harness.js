export const meta = {
  name: 'payments-harness',
  description: 'YhLibrary.Payments QA + code review + verify + refactor + final verification',
  whenToUse: 'After changes to src/YhLibrary.Payments*: test, review, apply confirmed fixes, re-verify',
  phases: [
    { title: 'QA', detail: 'payments-qa writes tests and runs suite + scenarios' },
    { title: 'Review', detail: '3 read-only reviewers by lens' },
    { title: 'Verify', detail: 'adversarially verify review findings + QA suspected bugs' },
    { title: 'Refactor', detail: 'refactorer applies confirmed findings' },
    { title: 'Final', detail: 'full build, tests, scenario matrix' },
  ],
}

const ROOT = 'D:\\code\\C#\\MyLibrary'
const SCRATCH = args && args.scratch ? args.scratch : ROOT
const SCOPE = 'src/YhLibrary.Payments.Abstractions, src/YhLibrary.Payments, src/YhLibrary.Payments.Testing, tools/YhLibrary.Payments.TestTool'

const QA_SCHEMA = { type: 'object', properties: {
  testsAdded: { type: 'array', items: { type: 'object', properties: { file: {type:'string'}, test: {type:'string'} }, required: ['file','test'] } },
  passed: {type:'integer'}, total: {type:'integer'},
  scenariosPassed: {type:'integer'}, scenariosTotal: {type:'integer'},
  failures: { type: 'array', items: {type:'string'} },
  suspectedBugs: { type: 'array', items: { type: 'object', properties: { file:{type:'string'}, line:{type:'integer'}, summary:{type:'string'}, repro:{type:'string'} }, required: ['file','summary','repro'] } },
  gaps: { type: 'array', items: {type:'string'} },
}, required: ['testsAdded','passed','total','scenariosPassed','scenariosTotal','failures','suspectedBugs','gaps'] }

const FINDINGS_SCHEMA = { type: 'object', properties: {
  findings: { type: 'array', items: { type: 'object', properties: {
    severity: { type: 'string', enum: ['critical','major','minor'] },
    category: {type:'string'}, file: {type:'string'}, line: {type:'integer'},
    summary: {type:'string'}, failure: {type:'string'}, fix: {type:'string'},
  }, required: ['severity','category','file','line','summary','failure','fix'] } },
}, required: ['findings'] }

const VERDICT_SCHEMA = { type: 'object', properties: {
  verdicts: { type: 'array', items: { type: 'object', properties: {
    id: {type:'string'}, real: {type:'boolean'}, apply: {type:'boolean'}, severity: { type: 'string', enum: ['critical','major','minor'] }, reason: {type:'string'},
  }, required: ['id','real','apply','severity','reason'] } },
}, required: ['verdicts'] }

const REFACTOR_SCHEMA = { type: 'object', properties: {
  baseline: {type:'string'},
  applied: { type: 'array', items: { type: 'object', properties: { id:{type:'string'}, file:{type:'string'}, change:{type:'string'} }, required: ['id','file','change'] } },
  deferred: { type: 'array', items: { type: 'object', properties: { id:{type:'string'}, reason:{type:'string'} }, required: ['id','reason'] } },
  finalPassed: {type:'integer'}, finalTotal: {type:'integer'},
}, required: ['baseline','applied','deferred','finalPassed','finalTotal'] }

const FINAL_SCHEMA = { type: 'object', properties: {
  buildOk: {type:'boolean'}, warnings: {type:'integer'},
  tests: { type: 'array', items: { type: 'object', properties: { project:{type:'string'}, passed:{type:'integer'}, total:{type:'integer'} }, required: ['project','passed','total'] } },
  scenariosPassed: {type:'integer'}, scenariosTotal: {type:'integer'},
  scenarioJsonPath: {type:'string'},
  notes: { type: 'array', items: {type:'string'} },
}, required: ['buildOk','warnings','tests','scenariosPassed','scenariosTotal','scenarioJsonPath','notes'] }

const LENSES = [
  { key: 'async-resources', focus: 'checklist items 1-3: async & cancellation, resource lifetime, concurrency. Look hardest at StreamFramedChannel (semaphore, timeout/reset path, abandoned read task), TcpFramedChannel/SerialFramedChannel open/close, PaymentRegistryBuilder.Build cleanup, FakeTerminal.ListenTcpAsync, InMemoryDuplexStream, and the WPF pages (async void handlers, event subscriptions, dispose on close).' },
  { key: 'api-design', focus: 'checklist items 4-6: validation & nullability, modern clean C#, library API design. Check public surface (what should be internal), XML docs/exception docs, layering (Abstractions references only Framing), configuration JSON model, extensibility for real provider packages (e.g. a future YhLibrary.Payments.Kicc) and new channel kinds (MDB).' },
  { key: 'payment-domain', focus: 'checklist item 7: payment-domain correctness. Trace every exception path in PaymentProcessor.Pay/Cancel/Query and classify: could the request have reached the provider? Is Unknown vs Failed right? Is reconcile-by-query safe (e.g. NF mapped to Declined)? Cancel flow, idempotency by OrderId, amount/currency handling, shared channel across card+QR, online RequiresAction flow (is a Confirm step missing from the contract?).' },
]

phase('QA')
log('QA와 리뷰 3개를 병렬로 시작합니다 (리뷰어는 읽기 전용).')
const qaPromise = agent(
  `You are the payments-qa agent. Read ${ROOT}\\.claude\\agents\\payments-qa.md and follow it exactly (author -> run -> report). Repo root: ${ROOT}. Use ${SCRATCH} for scratch output (scenario json etc.). Return the report as the structured output. Remember: never edit src/; put real source bugs in suspectedBugs.`,
  { label: 'qa:payments', phase: 'QA', schema: QA_SCHEMA })

const reviewPromises = LENSES.map(l => agent(
  `You are the code-reviewer agent. Read ${ROOT}\\.claude\\agents\\code-reviewer.md and follow it exactly. Repo root: ${ROOT}. Scope: ${SCOPE}. Your lens: ${l.focus} Report only findings within your lens. Do NOT run dotnet build/test (another agent is building). Return findings as structured output (file paths repo-relative).`,
  { label: `review:${l.key}`, phase: 'Review', schema: FINDINGS_SCHEMA }))

const [qa, ...reviews] = await Promise.all([qaPromise, ...reviewPromises])

phase('Verify')
const all = []
reviews.forEach((r, i) => (r ? r.findings : []).forEach(f => all.push({ ...f, id: `R${all.length + 1}`, lens: LENSES[i].key })))
;(qa ? qa.suspectedBugs : []).forEach(b => all.push({ id: `Q${all.length + 1}`, severity: 'major', category: 'qa-suspected-bug', file: b.file, line: b.line || 0, summary: b.summary, failure: b.repro, fix: '(derive from repro)', lens: 'qa' }))
log(`리뷰 지적 ${all.length}건 → 반박 검증`)

let verdicts = []
if (all.length > 0) {
  const v = await agent(
    `You are an adversarial verifier for code-review findings in the C# repo at ${ROOT}. For EACH finding below, open the cited code and try to REFUTE it: is the described failure actually reachable? Default to real=false when you cannot show the failure path from the code. Also judge severity honestly (downgrade inflated ones) and set apply=true only if the fix is small, safe, and clearly worth doing now (critical/major real findings, and minor ones that are trivial one-liners). Do not edit files, do not run dotnet.\n\nFindings:\n${JSON.stringify(all, null, 2)}`,
    { label: 'verify:findings', phase: 'Verify', schema: VERDICT_SCHEMA })
  verdicts = v ? v.verdicts : []
}
const byId = Object.fromEntries(verdicts.map(v => [v.id, v]))
const confirmed = all.filter(f => byId[f.id] && byId[f.id].real && byId[f.id].apply).map(f => ({ ...f, severity: byId[f.id].severity }))
log(`확정 ${confirmed.length}건 / 기각 ${all.filter(f => byId[f.id] && !byId[f.id].real).length}건`)

phase('Refactor')
let refactor = null
if (confirmed.length > 0) {
  refactor = await agent(
    `You are the refactorer agent. Read ${ROOT}\\.claude\\agents\\refactorer.md and follow it exactly. Repo root: ${ROOT}. Affected test project: tests/YhLibrary.Payments.Tests (also build tools/YhLibrary.Payments.TestTool). Apply these confirmed findings (ids are stable, keep them in your report):\n${JSON.stringify(confirmed, null, 2)}`,
    { label: 'refactor:apply', phase: 'Refactor', schema: REFACTOR_SCHEMA })
}

phase('Final')
const final = await agent(
  `Final verification for the YhLibrary repo at ${ROOT}. Do not edit any files. 1) dotnet build YhLibrary.slnx --nologo and count warnings for the Payments projects and the TestTool (report total warnings in those projects). 2) Run dotnet test for tests/YhLibrary.Payments.Tests and also tests/YhLibrary.Framing.Tests (regression check), each with its csproj path. 3) Run tools/YhLibrary.Payments.TestTool/bin/Debug/net10.0-windows/YhPayTestTool.exe --run-scenarios "${SCRATCH}\\scenario-results.json" --suite payments and wait for it (PowerShell: Start-Process -Wait -PassThru), read the JSON and count passed. Report scenarioJsonPath as that full path. Put anything surprising in notes.`,
  { label: 'final:verify', phase: 'Final', schema: FINAL_SCHEMA })

return { qa, findings: all.map(f => ({ ...f, verdict: byId[f.id] || null })), refactor, final }
