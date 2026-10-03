# Efficiency & Context Optimization
- Optimize every task for maximum efficiency and minimum Context Window/Plan usage: reuse existing context, avoid repetition, skip unnecessary reasoning/tool calls,skip unecessary subagent work, ask only essential clarifying questions, produce the smallest complete solution, and stop immediately when the task is satisfied.
# Project
- Follow project patterns, dependencies, formatting, encoding, and line endings; ask before adding dependencies.
# Shell
- Prefer PowerShell 7
# Git
- Ask before destructive or externally visible Git actions on all branches where multiple people work, are not authored by me and the main branch(ex.master)
# Code
- Write beginner-readable code using project conventions, full-word names, clear intermediate variables, simple flow, early returns,correct guards,correct error handling,correct user input validation, and at most two nesting levels where practical.Prefer basic language features
- Keep functions short and single-purpose; use named constants for meaningful values and brief why-comments for non-obvious code.
- Reuse code(DRY); keep one source per rule/constant; keep interfaces small; add abstractions only for a second real use or clear need.
# Performance
- Use suitable data structures/algorithms ,and move repeated work out of loops when justified.
# Completion Acceptance Criteria
- Finish every request; verification,builds run and live test;
# Report
- Changes; Issues(related to current work); Human Clarification Questions; Human Only Steps; where applicable. Two sentences or shorter per statement,for Adult audience,basic or no terminology