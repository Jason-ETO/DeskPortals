const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const html = fs.readFileSync(require("node:path").join(__dirname, "../examples/task-board.hta"), "utf8");
const script = html.split("<script>")[1].split("</script>")[0];
const old = "2001-01-01", recent = new Date(Date.now() - 1000).toISOString();
const tasks = Array.from({length: 500}, (_, i) => ({id: "T-" + (100 + i), status: "完成", finished: recent}));
["待验收", "进行中", "等 Jason", "部分完成", "失败", "排队", "blocked", "返工", "未知", "待验收", "完成"]
  .forEach((status, i) => tasks.push({id: "T-" + i, status, finished: old}));
const before = JSON.stringify(tasks);
let rows;
const list = {
  scrollTop: 0,
  set innerHTML(value) {
    rows = Array.from(value.matchAll(/data-i="(\d+)" data-key="([^"]+)"/g), ([, i, id]) => {
      const row = {dataset: {i}, id};
      row.classList = {toggle(key, value) { row[key] = value; }};
      return row;
    });
  },
  querySelectorAll() { return rows; }
};
const stub = () => "";
const context = {list, data: {tasks}, tasks: [], shown: "", expandedKey: "", lastMinute: 0,
  $: () => ({}), when: stub, clock: stub, esc: String, short: String, icon: stub,
  styles: {}, names: {}, stamp: stub, dayBounds: (_, now) => [now - 7 * 86400000]};
const timeline = script.slice(script.indexOf("function timeline()"), script.indexOf('$("week").innerHTML = segments()', script.indexOf("function timeline()")));
const draw = script.slice(script.indexOf("function draw()"), script.indexOf("function run()"));
vm.runInNewContext(timeline + "}\n" + draw + "\ndraw()", context);
const visible = rows.filter(row => !row.out).map(row => row.id);
assert.deepEqual(visible.slice(0, 10), [9,0,5,8,7,6,4,3,2,1].map(n => "T-" + n));
assert.equal(visible.length, 510);
assert.equal(visible[10], "T-599");
assert.equal(visible.at(-1), "T-100");
assert.equal(JSON.stringify(tasks), before);
console.log("PASS: 10 old open tasks above 500 recent completions, old completion hidden, input unchanged");