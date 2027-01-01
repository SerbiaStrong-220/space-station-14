// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

const NEEDS_REVIEW = 'S: Needs Review';
const AWAITING_CHANGES = 'S: Awaiting Changes';
const READY_TO_MERGE = 'S: Ready to Merge';

function requirementsComplete(body) {
  // Ignore hidden checkboxes and examples in Markdown code blocks.
  const visible = (body ?? '').replace(/<!--[\s\S]*?(?:-->|$)/g, '');
  const sections = [];
  let section = null;
  let fence = null;

  for (const line of visible.split(/\r?\n/)) {
    const marker = line.match(/^ {0,3}(`{3,}|~{3,})(.*)$/);
    if (fence) {
      if (marker && marker[1][0] === fence[0] && marker[1].length >= fence.length && !marker[2].trim()) {
        fence = null;
      }
      continue;
    }
    if (marker) {
      fence = marker[1];
      continue;
    }

    const heading = line.match(/^ {0,3}(#{1,6})[ \t]+(.+?)\s*$/);
    if (heading) {
      const level = heading[1].length;
      const title = heading[2].replace(/[ \t]+#+$/, '').trim().toLowerCase();
      if (title === 'требования') {
        section = { level, checks: [] };
        sections.push(section);
      } else if (section && level <= section.level) {
        section = null;
      }
      continue;
    }

    if (!section) continue;

    const checkbox = line.match(/^ {0,3}(?:[-+*]|\d+[.)])[ \t]+\[([ xX])\][ \t]+(\S.*)$/);
    if (checkbox) {
      section.checks.push({ checked: checkbox[1].toLowerCase() === 'x', text: checkbox[2].trim() });
    }
  }

  if (sections.length !== 1) return false;

  const checks = sections[0].checks;
  return checks.length === 4 &&
    new Set(checks.map(check => check.text)).size === 4 &&
    checks.every(check => check.checked);
}

function canAutoAssign(pr) {
  if (pr.state !== 'open' || pr.draft || !requirementsComplete(pr.body)) return false;

  const labels = new Set(pr.labels.map(label => label.name));
  return labels.has(NEEDS_REVIEW) && !labels.has(AWAITING_CHANGES) && !labels.has(READY_TO_MERGE);
}

function checklistCompleted(event, currentBody) {
  return event.action === 'edited' &&
    event.changes?.body != null &&
    !requirementsComplete(event.changes.body.from) &&
    requirementsComplete(event.pull_request?.body ?? currentBody);
}

function reviewStatus(pr, event, preserveReady = false, preserveAwaiting = false) {
  if (pr.state !== 'open') return null;

  if (pr.draft || !requirementsComplete(pr.body)) return AWAITING_CHANGES;

  const labels = new Set(pr.labels.map(label => label.name));
  const explicitReview = event.action === 'review_requested' ||
    (event.action === 'labeled' && event.label?.name === NEEDS_REVIEW && labels.has(NEEDS_REVIEW));
  const completedChecklist = checklistCompleted(event, pr.body);

  if (preserveAwaiting) return AWAITING_CHANGES;
  if (event.action === 'labeled' && event.label?.name === AWAITING_CHANGES &&
      labels.has(AWAITING_CHANGES)) return AWAITING_CHANGES;
  if (completedChecklist || explicitReview) return NEEDS_REVIEW;

  if (labels.has(READY_TO_MERGE) && (event.action !== 'synchronize' || preserveReady)) {
    return READY_TO_MERGE;
  }

  // A reviewer/maintainer may request changes even with a complete checklist.
  // Resume on an explicit re-review request, checklist completion, or reopening.
  if (labels.has(AWAITING_CHANGES) &&
      !['opened', 'reopened', 'ready_for_review'].includes(event.action)) {
    return AWAITING_CHANGES;
  }

  return NEEDS_REVIEW;
}

module.exports = { NEEDS_REVIEW, AWAITING_CHANGES, READY_TO_MERGE, requirementsComplete, checklistCompleted, canAutoAssign, reviewStatus };
