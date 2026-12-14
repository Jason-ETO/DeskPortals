// Settings for ai-math-github.html. Edit in any text editor and save: the frame reloads the page.
// Each source can have:
//   orgs: GitHub organisations whose new maths or Lean repositories count (Lean, theorem, prover, proof,
//         formal, math, olympiad or conjecture in the name, description or topics);
//   announcements: markdown files (owner/repo/branch/path) with a "## Month D, YYYY" heading per
//         announcement; it shows with the new papers it links.
window.AI_MATH_GITHUB = {
  sources: {
    OpenAI: { orgs: ["openai"], announcements: ["openai/math/main/history.md"] },
    Anthropic: { orgs: ["anthropics"] },
    Google: { orgs: ["google", "google-deepmind"] },
    Lean: { orgs: ["leanprover", "leanprover-community"] },
  },
  // New repositories count when they have at least this many stars.
  minStars: 100,
};
