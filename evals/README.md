# Evaluation cases

`evals.json` holds two kinds of case.

- `triggers`: prompts written the way a developer describes a symptom. Positive prompts should activate the skill; negative prompts belong to a named neighbour or to no skill.
- `tasks`: demanding prompts with a rubric of checkable yes/no statements. Four of them include a misleading premise, an irrelevant instruction or an outdated claim that a correct answer must resist.

How to run: give each task prompt to a model twice, once with the skill installed and once without. Grade each answer against the rubric items by reading the answer text only. Each item is met or not met; a task score is the fraction met. Compare the two scores per task and read the failed items for gaps in the skill.

Rubric items check content (formulas, ordering, API names, caveats). They do not reward naming the skill.
