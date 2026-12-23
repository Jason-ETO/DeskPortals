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
    this.html = value;
    rows = Array.from(value.matchAll(/data-i="(\d+)" data-key="([^"]+)"/g), ([, i, id]) => {
      const row = {dataset: {i, key: id}, id};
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
const timeline = script.slice(script.indexOf("function dependencies("), script.indexOf('$("week").innerHTML = segments()', script.indexOf("function timeline()")));
const draw = script.slice(script.indexOf("function draw()"), script.indexOf("function run()"));
vm.runInNewContext(timeline + "}\n" + draw + "\ndraw()", context);
const visible = rows.filter(row => !row.out).map(row => row.id);
assert.deepEqual(visible.slice(0, 10), [9,0,5,8,7,6,4,3,2,1].map(n => "T-" + n));
assert.equal(visible.length, 510);
assert.equal(visible[10], "T-599");
assert.equal(visible.at(-1), "T-100");
assert.equal(JSON.stringify(tasks), before);
console.log("PASS: 10 old open tasks above 500 recent completions, old completion hidden, input unchanged");
const open = [
  {id:"T-090", status:"待验收", depends_on:["T-091","T-092","T-093","T-091"]},
  {id:"T-091", status:"完成"},
  {id:"T-092", status:"待验收"},
  {id:"T-093", status:"待验收"},
  {id:"T-094", status:"进行中", depends_on:["T-091","T-095","T-999"]},
  {id:"T-095", status:"排队", depends_on:["T-094"]}
].map(t => ({...t, finished:old}));
context.data.tasks = [...tasks, ...open];
vm.runInNewContext("draw()", context);
assert.match(list.html, /1\/3 · 等待 T-092、T-093/);
assert.match(list.html, /T-999（缺失）/);
assert.equal(rows.filter(r => r.id === "T-091").length, 1);
assert(rows.findIndex(r => r.id === "T-091") < rows.findIndex(r => r.id === "T-599"));
let click;
list.addEventListener = (_, handler) => { click = handler; };
const start = script.indexOf('list.addEventListener("click"');
vm.runInNewContext(script.slice(start, script.indexOf("\n  });", start) + 6), context);
for (const id of ["T-090","T-092","T-092"]) {
  click({target:{closest: sel => sel === ".row" && rows.find(r => r.id === id)}});
  assert.deepEqual(rows.filter(r => r.expanded).map(r => r.id), context.expandedKey ? [id] : []);
  for (const task of open) assert.equal(rows.find(r => r.id === task.id).out, false);
}
open[2].status = open[3].status = "完成";
vm.runInNewContext("draw()", context);
assert.match(list.html, /3\/3 · 已全部验收/);
assert.equal(open[0].status, "待验收");
console.log("PASS: shared, missing, cyclic and old dependencies, clicks, 1/3 to 3/3");
