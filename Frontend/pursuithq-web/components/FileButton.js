'use client';

import { useRef } from "react";

/**
 * A button that opens the camera or the file picker.
 *
 * `capture` goes straight to the back camera on a phone. Computers ignore it
 * and open the file picker, so only show a capture button on a touch device.
 */
export default function FileButton({ accept, capture = false, onFile, disabled, className, children }) {
  const input = useRef(null);

  return (
    <>
      <button type="button" onClick={() => input.current.click()} disabled={disabled} className={className}>
        {children}
      </button>
      <input
        ref={input}
        type="file"
        accept={accept}
        capture={capture ? "environment" : undefined}
        hidden
        onChange={(e) => {
          const file = e.target.files[0];
          // Cleared so that choosing the same file again still counts.
          e.target.value = "";
          if (file) onFile(file);
        }}
      />
    </>
  );
}
