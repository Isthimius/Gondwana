/* Public snapshot only. No credentials, external requests, or HTML injection. */
'use strict';

const LABELS = Object.freeze({
    passed: 'Passed',
    failed: 'Failed',
    warning: 'Warning',
    overdue: 'Overdue',
    running: 'Running',
    skipped: 'Skipped',
    unknown: 'Unknown',
    'no-run': 'No recent run',
});
const ATTENTION = new Set(['failed', 'warning', 'overdue', 'unknown']);
const BASE = 'https://github.com/Isthimius/Gondwana/actions';
const byId = (id) => document.getElementById(id);
let snapshot = null;
let refreshing = false;

function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text !== undefined && text !== null) {
        node.textContent = String(text);
    }
    if (className) {
        node.className = className;
    }
    return node;
}

function label(value) {
    return Object.hasOwn(LABELS, value) ? LABELS[value] : LABELS.unknown;
}

function indicator(value, text) {
    const node = element('span', text || label(value), 'status');
    node.dataset.status = Object.hasOwn(LABELS, value) ? value : 'unknown';
    return node;
}

function link(text, href) {
    const node = element('a', text);
    node.href = href;
    return node;
}

function runLink(run, text, job = null) {
    const id = Number(run.id);
    if (!Number.isSafeInteger(id) || id <= 0) {
        return element('span', text);
    }
    const attempt = Number(run.attempt);
    let url = BASE + '/runs/' + id;
    if (job && Number.isSafeInteger(Number(job.id)) && Number(job.id) > 0) {
        url += '/job/' + Number(job.id);
    } else if (Number.isSafeInteger(attempt) && attempt > 1) {
        url += '/attempts/' + attempt;
    }
    return link(text, url);
}

function dateText(value) {
    const date = new Date(value);
    return value && Number.isFinite(date.getTime()) ? date.toLocaleString() : 'Unknown time';
}

function durationText(seconds) {
    if (!Number.isFinite(seconds)) {
        return '';
    }
    const hours = Math.floor(seconds / 3600);
    const minutes = Math.floor(seconds / 60) % 60;
    return (hours ? hours + 'h ' : '') + (minutes ? minutes + 'm ' : '') + seconds % 60 + 's';
}

function needsAttention(stream) {
    return ATTENTION.has(stream.status) || stream.overdue || !stream.history_complete ||
        (stream.latest && !stream.latest.jobs_complete);
}

function updateFreshness(error = false) {
    const node = byId('freshness');
    const time = snapshot ? Date.parse(snapshot.collected_at) : NaN;
    const age = Date.now() - time;
    const stale = !Number.isFinite(time) || age > 3 * 3600 * 1000 || age < -300000;
    node.dataset.stale = String(stale || error);
    node.replaceChildren();
    if (!snapshot) {
        node.append('Snapshot unavailable. ', link('Check collector runs.', BASE + '/workflows/repository-health.yml'));
        return;
    }
    const prefix = error ? 'Refresh failed; showing the last loaded snapshot. ' :
        stale ? 'Snapshot may be stale. ' : '';
    node.append(prefix + 'Collected ' + dateText(snapshot.collected_at) +
        ' (local time). ', link('Collector runs', BASE + '/workflows/repository-health.yml'));
}

function renderOverview(streams) {
    const metrics = byId('metrics');
    metrics.replaceChildren();
    for (const value of ['failed', 'warning', 'overdue', 'passed', 'running', 'unknown', 'skipped', 'no-run']) {
        const count = streams.filter((stream) => stream.status === value).length;
        const box = element('div', null, 'metric');
        box.append(element('strong', count), indicator(value));
        metrics.append(box);
    }
    const attention = byId('attention');
    attention.replaceChildren();
    const flagged = streams.filter(needsAttention);
    const active = streams.filter((stream) => stream.active_count > 0).length;
    if (!flagged.length) {
        attention.append(element('p', 'No known failures or warnings in the latest completed workflow results.'));
    } else {
        attention.append(element('p', flagged.length + ' workflow stream(s) need attention.'));
        const list = element('ul');
        const order = {failed: 0, overdue: 1, warning: 2, unknown: 3};
        for (const stream of [...flagged].sort((a, b) => (order[a.status] ?? 4) - (order[b.status] ?? 4))) {
            const item = element('li');
            const checkLink = link(stream.label, '#check-' + stream.key);
            checkLink.addEventListener('click', () => {
                const check = byId('check-' + stream.key);
                if (check) {
                    check.open = true;
                }
            });
            item.append(checkLink, ' — ', indicator(stream.status));
            if (stream.overdue && stream.status !== 'overdue') {
                item.append(' · overdue');
            }
            if (!stream.history_complete || (stream.latest && !stream.latest.jobs_complete)) {
                item.append(' · incomplete data');
            }
            list.append(item);
        }
        attention.append(list);
    }
    if (active) {
        attention.append(element('p', active + ' stream(s) also have work in progress.'));
    }
}

function renderRunLine(run, prefix) {
    const line = element('p');
    line.append(prefix, runLink(run, 'Run #' + run.id), ' · ' + dateText(run.created_at));
    if (run.sha) {
        line.append(' · ' + run.sha);
    }
    const elapsed = durationText(run.duration_seconds);
    if (elapsed) {
        line.append(' · ' + elapsed);
    }
    return line;
}

function renderJobs(run, body) {
    if (!run.jobs_complete) {
        body.append(element('p', 'Job metadata is incomplete or unavailable.', 'muted'));
    }
    if (!run.jobs.length) {
        body.append(element('p', 'No job details available for this run.', 'muted'));
        return;
    }
    const jobs = element('div', null, 'job-list');
    for (const job of run.jobs) {
        const details = element('details');
        const summary = element('summary');
        summary.append(indicator(job.status), ' · ' + job.name);
        const elapsed = durationText(job.duration_seconds);
        if (elapsed) {
            summary.append(' · ' + elapsed);
        }
        details.append(summary);
        details.append(runLink(run, 'Open job logs on GitHub', job));
        const steps = element('ul', null, 'steps');
        for (const step of job.steps) {
            const item = element('li');
            item.append(indicator(step.status), ' · ' + step.name);
            const time = durationText(step.duration_seconds);
            if (time) {
                item.append(' · ' + time);
            }
            steps.append(item);
        }
        details.append(steps);
        jobs.append(details);
    }
    body.append(jobs);
}

function renderCheck(stream, open) {
    const details = element('details', null, 'check');
    details.id = 'check-' + stream.key;
    details.open = open;
    const summary = element('summary');
    const heading = element('span', null, 'check-heading');
    heading.append(element('span', stream.label, 'check-title'), indicator(stream.status));
    if (stream.active_count) {
        heading.append(indicator('running', stream.active_count + ' active'));
    }
    if (stream.overdue && stream.status !== 'overdue') {
        heading.append(indicator('overdue'));
    }
    summary.append(heading);
    details.append(summary);
    const body = element('div', null, 'check-body');
    if (stream.overdue) {
        body.append(element('p', 'No scheduled run started within the ' + stream.max_age_hours + '-hour tolerance.'));
    }
    if (!stream.history_complete) {
        body.append(element('p', 'Run history is incomplete (unavailable API data or pagination limit).', 'muted'));
    }
    if (stream.active_count) {
        const active = element('p');
        active.append('Currently active: ');
        stream.active.forEach((run, i) => {
            if (i) {
                active.append(' · ');
            }
            active.append(runLink(run, 'Run #' + run.id));
        });
        if (stream.active_count > stream.active.length) {
            active.append(' · and more');
        }
        body.append(active);
    }
    if (stream.latest) {
        body.append(renderRunLine(stream.latest, 'Latest completed result (' + label(stream.latest.status) + '): '));
        if (stream.last_success) {
            body.append(renderRunLine(stream.last_success, 'Last successful run in history: '));
        }
        renderJobs(stream.latest, body);
    } else {
        body.append(element('p', 'No completed result available within the collected 30-day window.'));
    }
    if (stream.recent_failures.length) {
        const line = element('p');
        line.append('Recent failures or cancellations (may be resolved): ');
        stream.recent_failures.forEach((run, i) => {
            if (i) {
                line.append(' · ');
            }
            line.append(runLink(run, dateText(run.created_at)));
        });
        body.append(line);
    }
    details.append(body);
    return details;
}

function renderGroups(streams) {
    const target = byId('groups');
    const open = new Set([...target.querySelectorAll('details.check[open]')].map((node) => node.id));
    target.replaceChildren();
    const onlyAttention = byId('attention-only').checked;
    const groups = Map.groupBy ? Map.groupBy(streams, (stream) => stream.group) :
        streams.reduce((map, stream) => map.set(stream.group, [...(map.get(stream.group) || []), stream]), new Map());
    for (const [name, items] of groups) {
        const visible = items.filter((stream) => !onlyAttention || needsAttention(stream));
        if (!visible.length) {
            continue;
        }
        const group = element('div', null, 'group');
        group.append(element('h3', name));
        for (const stream of visible) {
            group.append(renderCheck(stream, open.has('check-' + stream.key)));
        }
        target.append(group);
    }
    if (!target.children.length) {
        target.append(element('p', 'No workflow streams match the filter.'));
    }
}

function renderHistory(streams) {
    const legend = byId('legend');
    legend.replaceChildren();
    Object.keys(LABELS).forEach((value) => legend.append(indicator(value,
        value === 'no-run' ? 'No run that day' : null)));
    const target = byId('history');
    target.replaceChildren();
    const detail = element('p', 'Select a day to see its status and run count.', 'muted');
    detail.id = 'history-detail';
    detail.setAttribute('aria-live', 'polite');
    target.append(detail);
    for (const stream of streams) {
        const row = element('div', null, 'history-row');
        row.append(element('span', stream.label));
        const days = element('div', null, 'days');
        for (const day of stream.history) {
            const text = stream.label + ' · ' + day.date + ' UTC · ' +
                label(day.status) + ' · ' + day.count + ' observed run(s)' +
                (day.partial ? ' · incomplete coverage' : '');
            const cell = element('button', null, 'day');
            cell.type = 'button';
            cell.tabIndex = day === stream.history[0] ? 0 : -1;
            cell.dataset.status = day.status;
            cell.dataset.partial = String(day.partial);
            cell.title = text;
            cell.setAttribute('aria-label', text);
            cell.addEventListener('click', () => {
                detail.textContent = text;
                for (const button of days.children) {
                    button.tabIndex = button === cell ? 0 : -1;
                }
            });
            cell.addEventListener('keydown', (event) => {
                const buttons = [...days.children];
                const index = buttons.indexOf(cell);
                const destination = {ArrowLeft: index - 1, ArrowRight: index + 1,
                    Home: 0, End: buttons.length - 1}[event.key];
                if (destination !== undefined && buttons[destination]) {
                    event.preventDefault();
                    cell.tabIndex = -1;
                    buttons[destination].tabIndex = 0;
                    buttons[destination].focus();
                }
            });
            cell.addEventListener('focus', () => { detail.textContent = text; });
            days.append(cell);
        }
        row.append(days);
        target.append(row);
    }
}

async function refresh() {
    if (refreshing) {
        return;
    }
    refreshing = true;
    try {
        const response = await fetch('snapshot.json', {cache: 'no-store'});
        if (!response.ok) {
            throw new Error('Snapshot request failed');
        }
        const next = await response.json();
        if (next.schema !== 1 || !Array.isArray(next.streams) ||
            !Number.isFinite(Date.parse(next.collected_at))) {
            throw new Error('Unsupported snapshot');
        }
        if (!snapshot || Date.parse(next.collected_at) > Date.parse(snapshot.collected_at)) {
            renderOverview(next.streams);
            renderGroups(next.streams);
            renderHistory(next.streams);
            snapshot = next;
            for (const id of ['overview', 'checks', 'historical']) {
                byId(id).hidden = false;
            }
        }
        updateFreshness();
    } catch {
        updateFreshness(true);
    } finally {
        refreshing = false;
    }
}

byId('refresh').addEventListener('click', refresh);
byId('attention-only').addEventListener('change', () => {
    if (snapshot) {
        renderGroups(snapshot.streams);
    }
});
refresh();
setInterval(refresh, 300000);
