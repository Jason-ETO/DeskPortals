// Settings for ai-math-github.html. Edit in any text editor and save: the frame reloads the page.
// Repositories added or removed with the page's buttons are kept in the page on top of this list.
window.AI_MATH_GITHUB = {
  // New repos: repositories created in the last 14 days with any of these GitHub topics.
  topics: ["theorem-proving", "autoformalization", "ai-for-math"],
  // Watched repositories (owner/name) for Commits and Releases. Each one costs a request per
  // refresh, and GitHub allows 60 an hour without a token, so keep the list under about 40.
  watched: [
    "leanprover/lean4", "leanprover-community/mathlib4", "leanprover-community/repl",
    "google-deepmind/formal-conjectures", "google-deepmind/formal-papers",
    "deepseek-ai/DeepSeek-Prover-V2", "Goedel-LM/Goedel-Prover-V2", "ByteDance-Seed/Seed-Prover",
    "lean-dojo/LeanDojo", "lean-dojo/LeanCopilot", "trishullab/PutnamBench",
    "NousResearch/proof-finder", "openai/miniF2F",
  ],
};
