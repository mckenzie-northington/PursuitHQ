'use client';

import { useEffect, useRef } from "react";
import { QRCodeSVG } from "qrcode.react";

/**
 * Shows the QR code that connects a phone. `phone` comes from usePhoneLink,
 * which does the waiting, so closing this does not stop a photo arriving.
 */
export default function PhonePhotoDialog({ phone, onClose }) {
  const { url, error, expired } = phone;
  const closeButton = useRef(null);

  // Focus moves in, and goes back to the button that opened this on the way out.
  useEffect(() => {
    const before = document.activeElement;
    closeButton.current?.focus();
    return () => before?.focus?.();
  }, []);

  useEffect(() => {
    const onKey = (e) => e.key === "Escape" && onClose();
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [onClose]);

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center px-6 py-6">
      <button
        type="button"
        aria-label="Close"
        tabIndex={-1}
        onClick={onClose}
        className="absolute inset-0 h-full w-full bg-slate-900/25"
      />

      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="phone-title"
        className="relative max-h-full w-full max-w-sm overflow-y-auto rounded-xl border border-slate-200 bg-white shadow-xl"
      >
        <div className="flex items-center justify-between border-b border-slate-200 px-5 py-4">
          <h2 id="phone-title" className="font-medium text-slate-900">
            Use your phone&apos;s camera
          </h2>
          <button
            type="button"
            ref={closeButton}
            onClick={onClose}
            className="rounded-md px-2 py-1 text-sm text-slate-500 hover:bg-slate-100"
          >
            Close
          </button>
        </div>

        <div className="px-5 py-5 text-center">
          <p className="text-sm text-slate-600">
            Scan this with your phone&apos;s camera, then take a photo of the problem. It shows up here.
            If your phone asks you to log in, it goes straight to the photo page afterwards.
          </p>

          <div className="mx-auto mt-4 flex h-56 w-56 items-center justify-center">
            {error || expired ? (
              <button
                type="button"
                onClick={phone.connect}
                className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700"
              >
                Get a new code
              </button>
            ) : url ? (
              // Always black on white: many cameras cannot read an inverted code.
              <QRCodeSVG value={url} size={224} marginSize={4} title="QR code to open on your phone" />
            ) : null}
          </div>

          {error ? (
            <p role="alert" className="mt-4 text-sm text-red-700">{error}</p>
          ) : (
            <p role="status" className="mt-4 text-sm text-slate-600">
              {expired
                ? "That code ran out."
                : url
                  ? "Waiting for your first photo..."
                  : "Making a code..."}
            </p>
          )}

          <p className="mt-2 text-xs text-slate-500">
            You only scan once. Keep the page open on your phone and every photo comes here.
          </p>
        </div>
      </div>
    </div>
  );
}
