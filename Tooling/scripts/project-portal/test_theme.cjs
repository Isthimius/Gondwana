const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.resolve(__dirname, '../../../docs/portal/theme.js'), 'utf8');
const key = 'gondwana.portal.theme';

function page(storage) {
    const root = {
        dataset: {},
        removeAttribute(name) {
            assert.equal(name, 'data-theme');
            delete this.dataset.theme;
        }
    };
    const documentEvents = {};
    const windowEvents = {};
    const selectEvents = {};
    const select = {
        value: '',
        parentElement: {hidden: true},
        addEventListener(name, callback) { selectEvents[name] = callback; }
    };
    vm.runInNewContext(source, {
        localStorage: storage,
        document: {
            documentElement: root,
            addEventListener(name, callback) { documentEvents[name] = callback; },
            querySelector() { return select; }
        },
        window: {addEventListener(name, callback) { windowEvents[name] = callback; }}
    });
    documentEvents.DOMContentLoaded();
    return {
        root, select,
        choose(value) { select.value = value; selectEvents.change(); },
        storageChanged() { windowEvents.storage({key}); }
    };
}

test('dark/light selection persists across portal and dashboard; system removes override', () => {
    const values = new Map();
    const storage = {getItem: (k) => values.get(k), setItem: (k, v) => values.set(k, v)};
    const portal = page(storage);
    assert.equal(portal.select.value, 'system');
    assert.equal(portal.select.parentElement.hidden, false);
    portal.choose('dark');
    assert.equal(portal.root.dataset.theme, 'dark');
    assert.equal(values.get(key), 'dark');
    const dashboard = page(storage);
    assert.equal(dashboard.root.dataset.theme, 'dark');
    dashboard.choose('light');
    portal.storageChanged();
    assert.equal(portal.root.dataset.theme, 'light');
    assert.equal(portal.select.value, 'light');
    portal.choose('system');
    assert.equal(portal.root.dataset.theme, undefined);
    assert.equal(values.get(key), 'system');
    assert.equal(page(storage).root.dataset.theme, undefined);
});

test('invalid or disabled storage falls back to system but allows page-level changes', () => {
    const invalid = page({getItem: () => 'unexpected', setItem() {}});
    assert.equal(invalid.select.value, 'system');
    const blocked = page({getItem() { throw Error('disabled'); }, setItem() { throw Error('disabled'); }});
    assert.equal(blocked.root.dataset.theme, undefined);
    blocked.choose('dark');
    assert.equal(blocked.root.dataset.theme, 'dark');
});
