// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

const { NEEDS_REVIEW, AWAITING_CHANGES, READY_TO_MERGE, requirementsComplete,
  checklistCompleted, reviewStatus } = require('./pr-review-readiness.cjs');

const { readChangelog, MISSING_CHANGELOG } = require('../../ToolsSS220/DiscordChangelog/changelog.cjs');

const SIZE_LABELS = ['Size: XS', 'Size: S', 'Size: M', 'Size: L', 'Size: XL'];
const STATUS_LABELS = [NEEDS_REVIEW, AWAITING_CHANGES, READY_TO_MERGE];
const AI_LABEL = 'AI-Assisted';
const CL_VALID = 'CL: Valid';
const CL_INVALID = 'CL: Invalid';
const CL_EXEMPT = 'CL: Not Required';
const CL_LABELS = [CL_VALID, CL_INVALID, CL_EXEMPT];
const CL_DEFINITIONS = {
  [CL_VALID]: { color: '2DA44E', description: 'Список изменений соответствует формату публикации.' },
  [CL_INVALID]: { color: 'CF222E', description: 'Список изменений отсутствует или содержит ошибки формата.' },
  [CL_EXEMPT]: { color: '6E7781', description: 'Мейнтейнер разрешил отсутствие списка изменений.' }
};
const CODE = 'Changes: C#';
const NO_CODE = 'Changes: No C#';
const TYPE_LABELS = {
  BALANCE: 'T: Balance',
  QOL: 'T: QoL',
  PERF: 'T: Performance',
  OPT: 'T: Performance',
  REFACTOR: 'T: Refactor',
  RFM: 'T: Refactor',
  CLEANUP: 'T: Cleanup'
};

function sizeLabel(pr) {
  const count = pr.additions + pr.deletions;
  if (count < 10) return SIZE_LABELS[0];
  if (count < 100) return SIZE_LABELS[1];
  if (count < 1000) return SIZE_LABELS[2];
  if (count < 5000) return SIZE_LABELS[3];
  return SIZE_LABELS[4];
}

function declaredTypes(title) {
  const prefix = title.match(/^(?:\s*\[[^\]\n]+\])+/)?.[0] ?? '';
  const tags = [...prefix.matchAll(/\[([^\]]+)\]/g)].map(match => match[1].trim().toUpperCase());
  return new Set(tags.map(tag => TYPE_LABELS[tag]).filter(Boolean));
}

function codeChanges(before, after, files) {
  const stable = before.head.sha === after.head.sha && before.base.sha === after.base.sha
    && before.changed_files === after.changed_files;
  const hasAllPaths = files.every(file => typeof file.filename === 'string'
    && (file.status !== 'renamed' || typeof file.previous_filename === 'string'));
  const complete = stable && hasAllPaths && Number.isInteger(after.changed_files)
    && files.length === after.changed_files
    && new Set(files.map(file => file.filename)).size === files.length;
  const hasCode = stable && files.some(file =>
    /\.cs$/i.test(file.filename) || /\.cs$/i.test(file.previous_filename ?? ''));

  return { complete, hasCode };
}

function declaresAi(pr) {
  return /^\s*- \[[xX]\] При подготовке этого PR использовался ИИ\.\s*$/m.test(pr.body ?? '');
}

function changelogStatus(pr) {
  const title = '#' + pr.number + ': ' + pr.title;
  const { problem } = readChangelog(pr.body, pr.user.login, title);
  const exempt = pr.labels.some(label => label.name === CL_EXEMPT);

  if (problem === MISSING_CHANGELOG && exempt) return { desired: CL_EXEMPT, problem };
  return { desired: problem ? CL_INVALID : CL_VALID, problem };
}

function planLabels(pr, code, status, changelog = null) {
  const current = new Set(pr.labels.map(label => label.name));
  const add = new Set();
  const remove = new Set();

  function exclusive(group, desired) {
    if (!current.has(desired)) add.add(desired);
    for (const name of group) {
      if (name !== desired && current.has(name)) remove.add(name);
    }
  }

  if (code.hasCode) {
    exclusive([CODE, NO_CODE], CODE);
  } else if (code.complete) {
    exclusive([CODE, NO_CODE], NO_CODE);
  } else if (current.has(NO_CODE)) {
    // An incomplete listing never proves that C# is absent.
    remove.add(NO_CODE);
  }

  exclusive(SIZE_LABELS, sizeLabel(pr));

  // Disclosures and manually assigned types are intentionally not removed.
  if (declaresAi(pr) && !current.has(AI_LABEL)) add.add(AI_LABEL);
  for (const name of declaredTypes(pr.title)) {
    if (!current.has(name)) add.add(name);
  }

  if (status) exclusive(STATUS_LABELS, status);
  if (changelog) exclusive(CL_LABELS, changelog);

  return { add: [...add], remove: [...remove] };
}

async function ensureLabel(github, repo, name) {
  const definition = CL_DEFINITIONS[name] ?? (name === AI_LABEL
    ? { color: 'a371f7', description: 'При подготовке PR использовался ИИ.' }
    : { color: 'ededed' });
  try {
    await github.rest.issues.getLabel({ ...repo, name });
  } catch (error) {
    if (error.status !== 404) throw error;
    try {
      await github.rest.issues.createLabel({ ...repo, name, ...definition });
    } catch (createError) {
      if (createError.status !== 422) throw createError;
      await github.rest.issues.getLabel({ ...repo, name });
    }
  }
}

async function determineStatus(github, issue, pr, event) {
  const labels = new Set(pr.labels.map(label => label.name));
  let preserveReady = false;
  let preserveAwaiting = false;
  const eventTime = Date.parse(event.pull_request?.updated_at);

  if (event.action === 'synchronize' && !pr.draft && requirementsComplete(pr.body)) {
    if (event.after !== pr.head.sha) return null;
    if (labels.has(READY_TO_MERGE) && Number.isFinite(eventTime)) {
      const timeline = await github.paginate(github.rest.issues.listEvents, { ...issue, per_page: 100 });
      preserveReady = timeline.some(entry => entry.event === 'labeled'
        && entry.label?.name === READY_TO_MERGE && Date.parse(entry.created_at) > eventTime);
    }
  }

  // A queued checklist completion may be older than a maintainer's later change request.
  const resume = checklistCompleted(event, pr.body) || event.action === 'review_requested'
    || (event.action === 'labeled' && event.label?.name === NEEDS_REVIEW);
  if (!pr.draft && requirementsComplete(pr.body) && labels.has(AWAITING_CHANGES) && resume
      && Number.isFinite(eventTime)) {
    const timeline = await github.paginate(github.rest.issues.listEvents, { ...issue, per_page: 100 });
    preserveAwaiting = timeline.some(entry => entry.event === 'labeled'
      && entry.label?.name === AWAITING_CHANGES && entry.actor?.type === 'User'
      && Date.parse(entry.created_at) > eventTime);

    if (!preserveAwaiting) {
      const reviews = await github.paginate(github.rest.pulls.listReviews, {
        owner: issue.owner, repo: issue.repo, pull_number: issue.issue_number, per_page: 100
      });
      preserveAwaiting = reviews.some(review => review.state === 'CHANGES_REQUESTED'
        && Date.parse(review.submitted_at) > eventTime);
    }
  }

  return reviewStatus(pr, event, preserveReady, preserveAwaiting);
}

async function updateLabels(github, context, core) {
  const repo = context.repo;
  const params = { ...repo, pull_number: context.issue.number };
  const issue = { ...repo, issue_number: context.issue.number };

  const { data: before } = await github.rest.pulls.get(params);
  if (before.state !== 'open') return;

  // Preserve the AI disclosure behavior of the former standalone AI labeler.
  if (context.actor === 'IanComradeBot') {
    if (declaresAi(before) && !before.labels.some(label => label.name === AI_LABEL)) {
      await ensureLabel(github, repo, AI_LABEL);
      await github.rest.issues.addLabels({ ...issue, labels: [AI_LABEL] });
    }
    return;
  }

  let files = [];
  let listingError;
  try {
    files = await github.paginate(github.rest.pulls.listFiles, { ...params, per_page: 100 });
  } catch (error) {
    listingError = error;
  }

  let pr;
  try {
    ({ data: pr } = await github.rest.pulls.get(params));
  } catch (error) {
    // The second snapshot is essential for a negative C# assertion.
    try {
      await github.rest.issues.removeLabel({ ...issue, name: NO_CODE });
    } catch (removeError) {
      if (removeError.status !== 404) throw removeError;
    }
    throw error;
  }
  if (pr.state !== 'open') return;
  const code = listingError ? { complete: false, hasCode: false } : codeChanges(before, pr, files);
  if (!code.complete) core.warning('Incomplete or outdated file list; Changes: No C# was not applied.');

  let status = null;
  let statusError;
  try {
    status = await determineStatus(github, issue, pr, context.payload);
  } catch (error) {
    statusError = error;
    core.warning('Unable to verify review status; status labels were left unchanged.');
  }

  let changelog = null;
  let changelogError;
  try {
    changelog = changelogStatus(pr);
    if (changelog.desired === CL_INVALID) core.warning(changelog.problem);
    else core.info('Changelog status: ' + changelog.desired);
  } catch (error) {
    changelogError = error;
    core.warning('Unable to validate changelog; CL labels were left unchanged.');
  }

  const plan = planLabels(pr, code, status, changelog?.desired);
  for (const name of plan.add) {
    if (SIZE_LABELS.includes(name) || CL_LABELS.includes(name) || name === AI_LABEL) {
      await ensureLabel(github, repo, name);
    }
  }

  // Apply new labels first so Awaiting blocks assignment before Needs Review is removed.
  if (plan.add.length > 0) await github.rest.issues.addLabels({ ...issue, labels: plan.add });
  for (const name of plan.remove) {
    try {
      await github.rest.issues.removeLabel({ ...issue, name });
    } catch (error) {
      if (error.status !== 404) throw error;
    }
  }

  core.info('PR labels: +' + plan.add.join(', ') + ' / -' + plan.remove.join(', '));
  if (listingError) throw listingError;
  if (statusError) throw statusError;
  if (changelogError) throw changelogError;
}

module.exports = { sizeLabel, declaredTypes, codeChanges, changelogStatus, planLabels, determineStatus, updateLabels };
