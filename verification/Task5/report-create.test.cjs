// Run with node verification/Task5/report-create.test.cjs. No packages or browser required.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../Baladi.CitizenPortal/wwwroot/js/report-create.js'), 'utf8');
function fixture(nativeValid = true, jqueryValid = true) {
    const events = {};
    const button = { disabled: false, textContent: 'Submit Report' };
    const form = {
        querySelector: () => button,
        checkValidity: () => nativeValid,
        addEventListener: (name, handler) => { events[name] = handler; }
    };
    const window = {
        jQuery: () => ({ valid: () => jqueryValid }),
        addEventListener: (name, handler) => { events[name] = handler; }
    };
    vm.runInNewContext(source, { document: { getElementById: () => form }, window });
    const submit = (defaultPrevented = false) => {
        const event = { defaultPrevented, preventDefault() { this.defaultPrevented = true; } };
        events.submit(event);
        return event;
    };
    return { button, events, submit, window };
}
for (const args of [[false, true], [true, false]]) {
    const f = fixture(...args);
    f.submit();
    assert.equal(f.button.disabled, false, 'Invalid submissions must keep the button enabled');
}
const prevented = fixture();
prevented.submit(true);
assert.equal(prevented.button.disabled, false);
const valid = fixture();
valid.submit();
assert.equal(valid.button.disabled, true);
assert.equal(valid.submit().defaultPrevented, true, 'Second submission must be blocked');
valid.events.pageshow();
assert.equal(valid.button.disabled, false);
assert.equal(valid.button.textContent, 'Submit Report');
valid.submit();
assert.equal(valid.button.disabled, true);
const nativeOnly = fixture();
delete nativeOnly.window.jQuery;
nativeOnly.submit();
assert.equal(nativeOnly.button.disabled, true);
console.log('PASS: native/jQuery validation, prevented submission, double-click guard, page-cache restore, no-jQuery fallback');
