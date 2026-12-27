'use client';

import { useEffect, useRef } from "react";
import katex from "katex";
import "katex/dist/katex.min.css";

/**
 * One typeset equation. Loaded only when there is math on the page - import
 * it through components/RichText.js, never directly.
 *
 * KaTeX draws into the span itself, so no markup from the model passes through
 * dangerouslySetInnerHTML, and `trust: false` turns off the commands that can
 * make links or load images. Math it cannot read is shown as it was written.
 */
export default function MathSpan({ tex, display = false }) {
  const target = useRef(null);

  useEffect(() => {
    try {
      katex.render(tex, target.current, {
        displayMode: display,
        trust: false,
        maxSize: 20,
        maxExpand: 200,
      });
    } catch {
      target.current.textContent = tex;
    }
  }, [tex, display]);

  return (
    <span
      ref={target}
      // relative: KaTeX's screen-reader copy is absolutely positioned, and in a
      // scrolling list it would otherwise stretch the whole page.
      className={
        display ? "relative block max-w-full overflow-x-auto overflow-y-hidden py-1" : "relative"
      }
    />
  );
}
