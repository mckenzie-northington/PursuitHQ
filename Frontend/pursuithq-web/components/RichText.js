'use client';

import { Fragment, lazy, Suspense } from "react";

// KaTeX is large and most pages have no math, so it is fetched the first time
// an equation is actually shown.
const MathSpan = lazy(() => import("@/components/MathSpan"));

/**
 * Splits text into plain pieces and math.
 *
 * Understands $$...$$, \[...\], \(...\) and $...$. Single dollars follow
 * Pandoc's rule - no space just inside, no digit straight after - which is what
 * keeps "it costs $5 and then $6" as money. "\$" is always a dollar sign.
 */
const MATH =
  /\\\$|\$\$([\s\S]+?)\$\$|\\\[([\s\S]+?)\\\]|\\\(([\s\S]+?)\\\)|\$(?!\s)((?:\\.|[^$\n\\])*?(?:\\.|[^\s$\\]))\$(?!\d)/g;

export function splitMath(text) {
  const parts = [];
  let last = 0;

  const pushText = (value) => {
    if (!value) return;
    const previous = parts[parts.length - 1];
    if (previous && previous.text !== undefined) previous.text += value;
    else parts.push({ text: value });
  };

  for (const match of text.matchAll(MATH)) {
    pushText(text.slice(last, match.index));
    last = match.index + match[0].length;

    if (match[0] === "\\$") {
      pushText("$");
      continue;
    }

    const display = match[1] ?? match[2];
    parts.push({ tex: (display ?? match[3] ?? match[4]).trim(), display: display !== undefined });
  }

  pushText(text.slice(last));
  return parts;
}

export function Equation({ tex, display }) {
  return (
    <Suspense fallback={<span>{tex}</span>}>
      <MathSpan tex={tex} display={display} />
    </Suspense>
  );
}

/**
 * A single string that may contain math: a quiz question, an answer option, one
 * side of a flashcard. Everything else is left exactly as written, because
 * students type these too and an underscore should stay an underscore.
 */
export default function RichText({ text }) {
  if (!text) return null;

  return splitMath(text).map((part, i) =>
    part.tex !== undefined ? (
      <Equation key={i} tex={part.tex} display={part.display} />
    ) : (
      <Fragment key={i}>{part.text}</Fragment>
    )
  );
}
