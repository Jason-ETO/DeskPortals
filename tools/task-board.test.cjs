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
open[0].stale = true;
open[0].dir = "deskportals";
open[0].title = "七日视图日期轴";
open[0].description = "详细说明";
vm.runInNewContext("draw()", context);
assert.match(list.html, /class="label dir">deskportals<\/span><span class="tail"><span class="title">七日视图日期轴<\/span><span class="stuck">Stuck\?<\/span><span class="deps".*class="desc">详细说明</);
assert.match(list.html, /class="label dir">-<\/span>/);
assert.match(html, /\.row \.desc \{ display: none;/);
assert.match(html, /@media \(min-width: 520px\) \{[^@]*\.row \.desc \{ display: block;/);
assert.match(html, /\.row\.expanded \.desc \{ display: -webkit-box;/);
assert.doesNotMatch(html, /\.dir\s*\{[^}]*display:\s*none/);
assert.match(html, /\.tail \{ display: flex;/);
assert.doesNotMatch(html, /\.(?:dir|title|stuck|deps)\s*\{[^}]*grid-row:\s*[2-9]/);
console.log("PASS: project before title, placeholder and responsive description rules");

const ps = fs.readFileSync(require("node:path").join(__dirname, "../examples/task-board.ps1"), "utf8");
assert.match(ps, /Get-Dir \$state.work_dir \$task.title \$task.description/);
assert.match(ps, /Get-Dir \$record.work_dir \$record.title \$record.description/);
// Exercise the merge with synthetic rows, without accessing live records.
const merge = ps.slice(ps.indexOf("if ($folder[$record.task_id]"), ps.indexOf("$executor = $record.executor"));
const helper = ps.slice(ps.indexOf("function Get-Dir"), ps.indexOf("function Read-StatusFile"));
const command = helper + String.raw`
$ErrorActionPreference = 'Stop'
$actual = @(
Get-Dir 'D:\Documents\GitHub\deskportals\' 'Duet'
Get-Dir $null '客户 demo 模板'
Get-Dir $null 'Tapprove 客户体验'
Get-Dir 'D:/Obsidian Vault' '新ADIS看板'
Get-Dir 'Duet_Claude_Codex' ''
Get-Dir ' ' 'BADIS'
Get-Dir 'Obsidian Vault' 'DeskPortals'
Get-Dir 'Duet' 'Tapprove' '工作目录是ADIS'
Get-Dir $null 'Duet' '工作目录是deskportals。'
Get-Dir '' '' '(WorkDir 是 ADIS)'
Get-Dir 'D:\repo\.local\T-092' 'Tapprove'
Get-Dir 'wt-dpi' '' '讨论 Duet'
Get-Dir 'T-092' '' '工作目录是wt-dpi'
)
if (($actual -join ',') -cne 'deskportals,-,Tapprove,ADIS,Duet,-,DeskPortals,Duet,deskportals,ADIS,Tapprove,-,-') {
    throw "Unexpected projects: $actual"
}
$folder = @{'T-112' = $true}
foreach ($missing in $true, $false) {
    $needsDir = @{'T-112' = $missing}
    $row = [pscustomobject]@{dir = '-'; title = '本地标题'; status = 'running'; description = '本地描述'}
    if (!$missing) { $row.dir = 'Duet' }
    $byId = @{'T-112' = $row}
    foreach ($record in @(@{task_id='T-112'; status='review'; work_dir='deskportals'})) {
        ${merge}
        throw 'Non-final record replaced folder data'
    }
    $expected = if ($missing) { 'deskportals' } else { 'Duet' }
    if ($byId['T-112'].dir -ne $expected -or $row.status -ne 'running' -or $row.title -ne '本地标题') {
        throw 'Incorrect folder project fallback'
    }
}
`;
const result = require("node:child_process").spawnSync(process.platform === "win32" ? "powershell.exe" : "pwsh",
  ["-NoProfile", "-EncodedCommand", Buffer.from(command, "utf16le").toString("base64")], {stdio:"inherit"});
if (result.error?.code === "ENOENT" && process.platform !== "win32") {
  console.log("SKIP: pwsh unavailable");
} else {
  assert.equal(result.status, 0, result.error?.message);
  console.log("PASS: project folder, title fallback and unknown project");
}
