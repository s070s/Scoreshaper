// Prints the last long text of a helper: node ss-report.mjs <agent id>
import fs from 'node:fs';
const file = `C:/Users/GS/.claude/projects/C--Users-GS-Desktop-handoffs/21294cde-cfc2-47e1-9865-04c5f3cdd70c/subagents/agent-${process.argv[2]}.jsonl`;
const texts = [];
for (const line of fs.readFileSync(file, 'utf8').split('\n').filter(Boolean)) {
  let entry; try { entry = JSON.parse(line); } catch { continue; }
  if (entry.message?.role !== 'assistant' || !Array.isArray(entry.message.content)) continue;
  for (const part of entry.message.content) if (part.type === 'text') texts.push(part.text);
}
console.log(texts.filter(text => text.length > 1200).at(-1) ?? texts.slice(-3).join('\n---\n'));
