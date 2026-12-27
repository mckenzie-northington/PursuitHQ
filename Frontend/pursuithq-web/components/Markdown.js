'use client';

import { Fragment } from "react";
import { Equation, splitMath } from "@/components/RichText";

/**
 * A small markdown renderer for AI-written study guides.
 *
 * Hand-written rather than a library on purpose. It renders into React
 * elements and never touches dangerouslySetInnerHTML, so text coming back from
 * a model cannot inject markup into the page - which matters here, because
 * that text is influenced by whatever was inside the student's uploaded files.
 *
 * It handles what a study guide actually uses: headings, bullet and numbered
 * lists, bold, italics, inline code, fenced code blocks, tables, math, and
 * paragraphs. Images and links are shown as plain text.
 */
/**
 * @param breaks - keep single newlines as line breaks.
 *
 * Markdown normally folds a single newline into a space, which is right for
 * prose. It is wrong for a resume section someone typed by hand: they pressed
 * Enter because they wanted a new line, and silently joining those lines makes
 * the box feel broken.
 */
export default function Markdown({ text, breaks = false }) {
  if (!text) return null;

  return <div className="space-y-2 text-sm leading-relaxed">{renderBlocks(text, breaks)}</div>;
}

function renderBlocks(text, breaks) {
  const lines = text.replace(/\r\n/g, "\n").split("\n");
  const blocks = [];

  let paragraph = [];
  let list = null;
  let code = null;

  const flushParagraph = () => {
    if (paragraph.length === 0) return;

    blocks.push(
      <p key={`p-${blocks.length}`} className="text-slate-700">
        {breaks
          ? paragraph.map((line, i) => (
              <Fragment key={i}>
                {i > 0 && <br />}
                {inline(line)}
              </Fragment>
            ))
          : inline(paragraph.join(" "))}
      </p>
    );

    paragraph = [];
  };

  const flushList = () => {
    if (!list) return;

    const Tag = list.ordered ? "ol" : "ul";
    blocks.push(
      <Tag
        key={`l-${blocks.length}`}
        start={list.start}
        className={`ml-5 space-y-1 text-slate-700 ${
          list.ordered ? "list-decimal" : "list-disc"
        }`}
      >
        {list.items.map((item, i) => (
          <li key={i}>{inline(item)}</li>
        ))}
      </Tag>
    );
    list = null;
  };

  const flushAll = () => {
    flushParagraph();
    flushList();
  };

  for (let index = 0; index < lines.length; index++) {
    const line = lines[index];

    // Fenced code blocks swallow everything until the closing fence, so
    // markdown inside them is left alone.
    if (line.trimStart().startsWith("```")) {
      if (code === null) {
        flushAll();
        code = [];
      } else {
        blocks.push(
          <pre
            key={`c-${blocks.length}`}
            className="overflow-x-auto rounded-md bg-slate-900 px-3 py-2 text-xs text-slate-100"
          >
            <code>{code.join("\n")}</code>
          </pre>
        );
        code = null;
      }
      continue;
    }

    if (code !== null) {
      code.push(line);
      continue;
    }

    if (line.trim() === "") {
      flushAll();
      continue;
    }

    // An equation on lines of its own: $$ ... $$ or \[ ... \].
    const opener = /^\s*(\$\$|\\\[)/.exec(line)?.[1];
    if (opener) {
      const closer = opener === "$$" ? "$$" : "\\]";
      const from = line.indexOf(opener) + opener.length;
      let end = index;
      let tex = line.slice(from);

      while (!tex.trimEnd().endsWith(closer) && end + 1 < lines.length && lines[end + 1].trim()) {
        end += 1;
        tex += `\n${lines[end]}`;
      }

      // Anything after the closing marker means it is part of a sentence, and
      // an equation that never closes is just text. Both fall through.
      const body = tex.trimEnd().slice(0, -closer.length);
      if (tex.trimEnd().endsWith(closer) && body.trim() && !body.includes(closer)) {
        flushAll();
        blocks.push(<Equation key={`m-${blocks.length}`} tex={body.trim()} display />);
        index = end;
        continue;
      }
    }

    // A table is a row of cells followed by a row of dashes.
    if (line.includes("|") && isTableDivider(lines[index + 1])) {
      flushAll();

      const head = tableCells(line);
      const rows = [];
      index += 1;

      while (index + 1 < lines.length && lines[index + 1].includes("|") && lines[index + 1].trim()) {
        index += 1;
        rows.push(tableCells(lines[index]));
      }

      blocks.push(<Table key={`t-${blocks.length}`} head={head} rows={rows} />);
      continue;
    }

    const heading = /^(#{1,6})\s+(.*)$/.exec(line);
    if (heading) {
      flushAll();

      const level = heading[1].length;
      const size =
        level <= 1 ? "text-lg" : level === 2 ? "text-base" : "text-sm";

      blocks.push(
        <p key={`h-${blocks.length}`} className={`${size} mt-1 font-semibold text-slate-900`}>
          {inline(heading[2])}
        </p>
      );
      continue;
    }

    const bullet = /^\s*[-*+]\s+(.*)$/.exec(line);
    const numbered = /^\s*(\d{1,9})[.)]\s+(.*)$/.exec(line);

    if (bullet || numbered) {
      flushParagraph();

      const ordered = Boolean(numbered);
      const content = bullet ? bullet[1] : numbered[2];

      // Switching between bullets and numbers starts a new list rather than
      // mixing the two.
      if (!list || list.ordered !== ordered) {
        flushList();
        // The number as written: an equation between two steps splits the list,
        // and the second half must not begin again at 1.
        list = { ordered, start: ordered ? Number(numbered[1]) : undefined, items: [] };
      }

      list.items.push(content);
      continue;
    }

    flushList();
    paragraph.push(line.trim());
  }

  if (code !== null) {
    blocks.push(
      <pre
        key={`c-${blocks.length}`}
        className="overflow-x-auto rounded-md bg-slate-900 px-3 py-2 text-xs text-slate-100"
      >
        <code>{code.join("\n")}</code>
      </pre>
    );
  }

  flushAll();
  return blocks;
}

function isTableDivider(line) {
  return Boolean(line?.includes("|")) && tableCells(line).every((cell) => /^:?-+:?$/.test(cell));
}

/** Cells of one row. A | inside math or code, or written as \|, is not a divider. */
function tableCells(line) {
  const BAR = "\u0000";
  const row = line
    .trim()
    .replace(/`[^`]*`|\$(?!\s)[^$]*[^\s$]\$(?!\d)/g, (span) => span.replaceAll("|", BAR))
    .replace(/\\\|/g, BAR)
    .replace(/^\|/, "")
    .replace(/\|$/, "");

  return row.split("|").map((cell) => cell.replaceAll(BAR, "|").trim());
}

function Table({ head, rows }) {
  return (
    <div className="overflow-x-auto rounded-md border border-slate-200 bg-white">
      <table className="w-full text-left text-sm">
        <thead className="bg-slate-50 text-slate-900">
          <tr>
            {head.map((cell, i) => (
              <th key={i} scope="col" className="px-3 py-2 font-semibold">
                {inline(cell)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-200 text-slate-700">
          {rows.map((row, i) => (
            <tr key={i}>
              {head.map((_, j) => (
                <td key={j} className="px-3 py-2 align-top">
                  {inline(row[j] ?? "")}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Stands in for a code span or an equation while bold and italics are found. */
const HELD = /\uE000(\d+)\uE001/;

/**
 * Inline markup: `code`, **bold**, *italic* and math.
 *
 * Code and math are lifted out first and put back last. That way the stars and
 * underscores inside them are never read as emphasis, and a bold phrase can
 * still have an equation in the middle of it.
 */
function inline(text) {
  const held = [];
  const hold = (node) => `\uE000${held.push(node) - 1}\uE001`;

  const marked = text
    .replace(/[\uE000\uE001]/g, "")
    .split(/(`[^`]+`)/g)
    .map((piece) => {
      if (/^`[^`]+`$/.test(piece)) {
        return hold(
          <code className="rounded bg-slate-200 px-1 py-0.5 text-[0.85em] text-slate-800">
            {piece.slice(1, -1)}
          </code>
        );
      }

      return splitMath(piece)
        .map((part) =>
          part.tex !== undefined ? hold(<Equation tex={part.tex} display={part.display} />) : part.text
        )
        .join("");
    })
    .join("");

  // Split on a capturing group, so every odd piece is an index into `held`.
  const restore = (value) =>
    value
      .split(HELD)
      .map((piece, i) => <Fragment key={i}>{i % 2 === 1 ? held[Number(piece)] : piece}</Fragment>);

  return marked
    .split(/(\*\*[^*]+\*\*|\*[^*]+\*|__[^_]+__|_[^_]+_)/g)
    .filter((part) => part !== "")
    .map((part, i) => {
      if (/^(\*\*[^*]+\*\*|__[^_]+__)$/.test(part)) {
        return (
          <strong key={i} className="font-semibold text-slate-900">
            {restore(part.slice(2, -2))}
          </strong>
        );
      }

      if (/^(\*[^*]+\*|_[^_]+_)$/.test(part)) {
        return <em key={i}>{restore(part.slice(1, -1))}</em>;
      }

      return <Fragment key={i}>{restore(part)}</Fragment>;
    });
}
