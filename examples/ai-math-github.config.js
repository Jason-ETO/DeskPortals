// Settings for ai-math-github.html. Edit in any text editor and save: the frame reloads the page.
window.AI_MATH_GITHUB = {
  // Sources and their GitHub organisations. Only maths or Lean repositories count
  // (Lean, theorem, prover, proof, formal, math, olympiad or conjecture in the name, description or topics).
  sources: {
    OpenAI: ["openai"],
    Anthropic: ["anthropics"],
    Google: ["google", "google-deepmind"],
    Lean: ["leanprover", "leanprover-community"],
  },
  // Big news: repositories created in the last 7 days with at least this many stars.
  minStars: 100,
};
