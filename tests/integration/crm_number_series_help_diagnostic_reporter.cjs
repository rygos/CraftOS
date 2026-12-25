// QA-only reporter for one exact source. Never output step titles, values,
// locators, raw error text, stack, attachments, source content or page state.
const fs = require('node:fs');
const path = require('node:path');
const SOURCE = path.resolve(__dirname, '../e2e/crm-number-series.spec.ts');
const CASE = 'configures tenant-wide CRM numbers and creates immutable automatic customers and properties after migration';
const MAX = 2000;
const statuses = new Set(['passed', 'failed', 'timedOut', 'skipped', 'interrupted']);
const overallStatuses = new Set(['passed', 'failed', 'timedout', 'interrupted']);

function location(loc) {
  return loc && typeof loc.file === 'string' && path.resolve(loc.file) === SOURCE &&
    Number.isInteger(loc.line) && loc.line >= 9 && loc.line <= 149 ? loc.line : 0;
}
function target(test) {
  return test && test.title === CASE && test.location?.line === 9 && location(test.location) === 9;
}
function point(step) {
  const line = location(step.location);
  const category = step.category === 'pw:api' ? 'api' : step.category === 'expect' ? 'expect' : null;
  return line && category ? { line, category } : null;
}
function errorLine(error) {
  const direct = location(error?.location);
  if (direct) return direct;
  if (typeof error?.stack !== 'string') return 0;
  // Match only the exact pinned source path and bounded line/column,
  // not a basename embedded in an unrelated error or request value.
  const sourcePattern = SOURCE.replace(/[.*+?^\$\{\}()|[\]\\]/g, '\\$&');
  const match = new RegExp('(?:\\(|\\s)' + sourcePattern + ':(\\d{1,3}):(\\d{1,4})(?:\\)|\\s|$)').exec(error.stack);
  const line = match ? Number(match[1]) : 0;
  return Number.isInteger(line) && line >= 9 && line <= 149 ? line : 0;
}
function classify(result, error) {
  if (result.status === 'timedOut') return 'test-timeout';
  if (!error) return result.status === 'passed' ? 'none' : 'unknown';
  const message = typeof error.message === 'string' ? error.message : '';
  if (/Test timeout of \d+ms exceeded/i.test(message)) return 'test-timeout';
  if (/(?:Timed out \d+ms waiting for expect|expect\([^)]*\)[\s\S]*timeout)/i.test(message)) return 'expect-timeout';
  if (/(?:TimeoutError|Timeout \d+ms exceeded|timeout \d+ms exceeded)/i.test(message)) return 'locator-timeout';
  if (/strict mode violation/i.test(message)) return 'locator';
  if (/(?:AssertionError|expect\()/i.test(message)) return 'assertion';
  if (message) return 'framework';
  return 'unknown';
}
class SafeCrmDiagnostic {
  constructor() {
    this.valid = true;
    this.results = 0;
    this.begun = 0;
    this.ended = 0;
    this.lastBegin = null;
    this.lastEnd = null;
    this.lastFailed = null;
    this.status = 'unknown';
    this.kind = 'unknown';
    this.errorLine = 0;
  }
  onBegin(_config, suite) {
    const tests = suite.allTests();
    if (tests.length !== 1 || !target(tests[0])) this.valid = false;
  }
  onStepBegin(test, result, step) {
    if (!target(test) || result.retry !== 0) { this.valid = false; return; }
    const value = point(step);
    if (!value) return;
    if (this.begun >= MAX) { this.valid = false; return; }
    this.begun++;
    this.lastBegin = value;
  }
  onStepEnd(test, result, step) {
    if (!target(test) || result.retry !== 0) { this.valid = false; return; }
    const value = point(step);
    if (!value) return;
    if (this.ended >= MAX) { this.valid = false; return; }
    this.ended++;
    this.lastEnd = value;
    if (step.error) this.lastFailed = value;
  }
  onTestEnd(test, result) {
    this.results++;
    if (this.results !== 1 || !target(test) || result.retry !== 0 || !statuses.has(result.status)) {
      this.valid = false;
      return;
    }
    this.status = result.status;
    const errors = Array.isArray(result.errors) ? result.errors : [];
    this.kind = classify(result, errors[0]);
    this.errorLine = errors.map(errorLine).find(line => line !== 0) || 0;
  }
  onEnd(result) {
    const file = process.env.CRAFTOS_QA_DIAG_REPORT;
    if (!file || !path.isAbsolute(file) || path.basename(file) !== 'browser-diagnostic.json') return;
    const parent = fs.lstatSync(path.dirname(file));
    if (!parent.isDirectory() || parent.isSymbolicLink() || parent.uid !== process.getuid() ||
        (parent.mode & 0o777) !== 0o700) return;
    const overall = overallStatuses.has(result.status) ? result.status : 'unknown';
    const report = {
      schema: 1, valid: this.valid && this.results === 1 && overall !== 'unknown' && this.ended <= this.begun,
      results: this.results === 1 ? 1 : 0, status: this.status, overall,
      begun: this.begun, ended: this.ended,
      lastBegin: this.lastBegin, lastEnd: this.lastEnd, lastFailed: this.lastFailed,
      kind: this.kind, errorLine: this.errorLine
    };
    fs.writeFileSync(file, JSON.stringify(report) + '\n', { flag: 'wx', mode: 0o600, encoding: 'utf8' });
  }
}
module.exports = SafeCrmDiagnostic;
