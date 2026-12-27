/**
 * The PursuitHQ logo: a mark and the name in the serif.
 *
 * The mark is a summit, an upward line ending at a flag. It is drawn in
 * currentColor on a brand-colored tile, so the whole thing can sit on the light
 * header or on the dark green auth panel by passing `inverted`.
 *
 * One component rather than the name typed out per page, so the logo cannot
 * drift between the nav bar and the sign-in screens.
 */
export default function Wordmark({ size = "md", inverted = false, className = "" }) {
  const big = size === "lg";

  return (
    <span className={`inline-flex items-center gap-2.5 ${className}`}>
      <span
        className={`flex shrink-0 items-center justify-center rounded-[6px] ${
          big ? "h-8 w-8" : "h-7 w-7"
        } ${inverted ? "bg-[#eef3ef] text-indigo-900" : "bg-indigo-600 text-white"}`}
        aria-hidden="true"
      >
        <svg
          viewBox="0 0 24 24"
          className={big ? "h-5 w-5" : "h-[18px] w-[18px]"}
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
          strokeLinecap="round"
          strokeLinejoin="round"
        >
          <path d="M3.5 19 9 11.5l3.5 4L17 8" />
          <path d="M17 8V3.5l3.5 1.5L17 6.5" />
        </svg>
      </span>

      <span
        className={`font-serif font-semibold tracking-tight ${big ? "text-2xl" : "text-xl"} ${
          inverted ? "text-[#eef3ef]" : "text-slate-900"
        }`}
      >
        PursuitHQ
      </span>
    </span>
  );
}
