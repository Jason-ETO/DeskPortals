// Settings for ai-math-github.html. Edit in any text editor and save: the frame reloads the page.
// Each source can have:
//   orgs: GitHub organisations whose new maths or Lean repositories count (Lean, theorem, prover,
//         formal, math, olympiad or conjecture in the name, description or topics; not "proof" alone);
//   announcements: markdown files (owner/repo/branch/path) with a "## Month D, YYYY" heading per
//         announcement; each group of papers in it (an italic name, then a "- " list) shows as one item;
//   projects: repositories (owner/repo/branch) whose README lists one project per table row; a row added
//         in the last 7 days counts as a new project.
window.AI_MATH_GITHUB = {
  sources: {
    OpenAI: { orgs: ["openai"], announcements: ["openai/math/main/history.md"] },
    Anthropic: { orgs: ["anthropics"], projects: ["anthropics/formal-math/main"] },
    // Google DeepMind keeps no announcements file; its maths news comes as new repositories.
    Google: { orgs: ["google", "google-deepmind"] },
    Lean: { orgs: ["leanprover", "leanprover-community"] },
  },
  // New repositories count when they have at least this many stars.
  minStars: 100,
};
