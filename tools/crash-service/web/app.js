'use strict';
const $ = (id) => document.getElementById(id);
let offset = 0, currentQuery = '', activeReport = null, findFrom = 0, loading = false;
const size = (bytes) => bytes < 1024 ? `${bytes} B` : bytes < 1048576 ? `${(bytes / 1024).toFixed(1)} KiB` : `${(bytes / 1048576).toFixed(1)} MiB`;
const date = (seconds) => new Date(seconds * 1000).toLocaleString('zh-CN', {hour12: false});
function el(tag, text, className) { const node = document.createElement(tag); if (text !== undefined) node.textContent = text; if (className) node.className = className; return node; }
async function api(path) {
  const response = await fetch(path, {cache: 'no-store', credentials: 'same-origin'});
  if (!response.ok) throw new Error(response.status === 401 ? '登录已失效，请重新打开后台并登录。' : `读取失败（HTTP ${response.status}），请稍后刷新。`);
  return response.json();
}
function showError(error) { $('error').textContent = error.message; $('error').hidden = false; }
async function load() {
  if (loading) return;
  loading = true; $('refresh').disabled = true; $('error').hidden = true;
  try {
    const [stats, reports] = await Promise.all([api('/crashes/api/stats'), api(`/crashes/api/reports?q=${encodeURIComponent(currentQuery)}&offset=${offset}`)]);
    $('total').textContent = stats.total.toLocaleString(); $('recent').textContent = stats.last_24h.toLocaleString();
    $('signatures').textContent = stats.signatures.toLocaleString(); $('storage').textContent = size(stats.stored_bytes);
    $('quota').textContent = `容量上限 ${size(stats.quota_bytes)}`;
    document.querySelectorAll('[data-retention]').forEach(node => {node.textContent = stats.retention_days;});
    $('reports').replaceChildren(); $('result-count').textContent = reports.total.toLocaleString();
    for (const report of reports.items) {
      const row = el('tr', undefined, 'report-row'), when = new Date(report.created * 1000);
      const received = el('td'), day = el('span', when.toLocaleDateString('zh-CN'), 'date');
      day.append(el('span', when.toLocaleTimeString('zh-CN', {hour12: false}), 'time')); received.append(day); row.append(received);
      const title = el('td'), titleLine = el('div', undefined, 'crash-title');
      titleLine.append(el('span', '', 'severity'));
      const functionName = el('span', report.title, 'function'); functionName.title = report.title; titleLine.append(functionName);
      title.append(titleLine, el('span', `${report.id.slice(0, 12)} · ${report.signature}${report.truncated ? ' · 节选日志' : ''}`, 'report-id')); row.append(title);
      const version = el('td'); version.append(el('span', report.mod_version === 'unknown' ? '旧日志 · 未记录' : report.mod_version.slice(0, 10), report.mod_version === 'unknown' ? 'unknown' : 'version')); row.append(version);
      row.append(el('td', size(report.log_bytes), 'subtle'));
      const action = el('td'), button = el('button', '查看日志 →', 'text-button'); button.addEventListener('click', () => openReport(report.id)); action.append(button); row.append(action);
      $('reports').append(row);
    }
    $('empty').hidden = reports.total !== 0;
    $('page-info').textContent = reports.total ? `显示 ${offset + 1}–${offset + reports.items.length}，共 ${reports.total.toLocaleString()} 份` : '共 0 份报告';
    $('previous').disabled = offset === 0; $('next').disabled = offset + reports.limit >= reports.total;
  } catch (error) { showError(error); } finally { loading = false; $('refresh').disabled = false; }
}
async function openReport(id) {
  try {
    const report = await api(`/crashes/api/reports/${id}`); activeReport = report; findFrom = 0;
    $('detail-meta').replaceChildren();
    for (const [label, value] of [['接收', date(report.created)], ['报告', report.id.slice(0, 12)], ['Unity', report.engine_version], ['Mod', report.mod_version === 'unknown' ? '旧日志未记录构建' : report.mod_version.slice(0, 12)]]) {
      const item = el('span', label); item.append(el('strong', value)); $('detail-meta').append(item);
    }
    const lines = report.log.split('\n').length;
    $('log-text').textContent = report.log; $('line-numbers').textContent = Array.from({length: lines}, (_, i) => i + 1).join('\n');
    $('log-query').value = ''; $('log-status').textContent = `${lines.toLocaleString()} 行 · ${size(report.log_bytes)}`;
    $('download').href = `/crashes/api/reports/${id}/log`;
    $('detail').showModal(); $('log-pane').scrollTo(0, 0);
  } catch (error) { showError(error); }
}
function findInLog() {
  if (!activeReport || !$('log-query').value) return;
  const query = $('log-query').value.toLowerCase(), text = activeReport.log.toLowerCase();
  let index = text.indexOf(query, findFrom); if (index < 0) index = text.indexOf(query);
  if (index < 0) { $('log-status').textContent = '未找到'; return; }
  findFrom = index + query.length;
  const range = document.createRange(), textNode = $('log-text').firstChild;
  range.setStart(textNode, index); range.setEnd(textNode, index + query.length);
  const selection = window.getSelection(); selection.removeAllRanges(); selection.addRange(range);
  const rect = range.getBoundingClientRect(), pane = $('log-pane'), bounds = pane.getBoundingClientRect();
  pane.scrollTop += rect.top - bounds.top - 80; pane.scrollLeft += Math.max(0, rect.left - bounds.left - 100);
  $('log-status').textContent = `第 ${activeReport.log.slice(0, index).split('\n').length.toLocaleString()} 行`;
}
$('refresh').addEventListener('click', load);
$('search-form').addEventListener('submit', (event) => {event.preventDefault(); if (loading) return; currentQuery = $('query').value.trim(); offset = 0; load();});
$('previous').addEventListener('click', () => {if (!loading) {offset = Math.max(0, offset - 50); load();}});
$('next').addEventListener('click', () => {if (!loading) {offset += 50; load();}});
$('close-detail').addEventListener('click', () => $('detail').close());
$('detail').addEventListener('close', () => {activeReport = null; $('log-text').textContent = ''; $('line-numbers').textContent = '';});
$('find').addEventListener('click', findInLog);
$('log-query').addEventListener('input', () => {findFrom = 0;});
$('log-query').addEventListener('keydown', (event) => {if (event.key === 'Enter') {event.preventDefault(); findInLog();}});
load();
