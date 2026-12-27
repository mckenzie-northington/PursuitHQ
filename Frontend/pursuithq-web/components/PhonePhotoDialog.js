'use client';

import { useEffect, useRef, useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import { homework as homeworkApi } from "@/lib/api";

const POLL_MS = 2000;

/**
 * Shows a QR code, waits for a phone to send a photo with it, and hands that
 * photo to `onPhoto`.
 *
 * The code sits after the # in the address, which browsers never send to a
 * server, so it does not end up in anybody's logs.
 */
export default function PhonePhotoDialog({ onPhoto, onClose }) {
  const [link, setLink] = useState(null);
  const [expired, setExpired] = useState(false);
  const [error, setError] = useState("");
  // Changing this asks for a fresh code.
  const [attempt, setAttempt] = useState(0);
  const closeButton = useRef(null);

  // The latest callback, so that a re-render of the page behind does not
  // restart the wait with a new code.
  const deliver = useRef(onPhoto);
  useEffect(() => {
    deliver.current = onPhoto;
  });

  useEffect(() => {
    let active = true;
    let timer;

    async function check(id, until) {
      if (Date.now() > until) {
        setExpired(true);
        return;
      }

      try {
        const photo = await homeworkApi.takePhonePhoto(id);
        if (!active) return;
        if (photo) {
          deliver.current(photo);
          return;
        }
      } catch (err) {
        if (!active) return;
        if (err.status === 410) {
          setExpired(true);
          return;
        }
        // One dropped request on bad wifi is not worth stopping for.
      }

      timer = setTimeout(() => check(id, until), POLL_MS);
    }

    homeworkApi
      .phoneLink()
      .then((created) => {
        if (!active) return;
        setLink(`${window.location.origin}/phone#${created.code}`);
        check(created.id, Date.now() + created.expiresInSeconds * 1000);
      })
      .catch((err) => active && setError(err.message));

    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [attempt]);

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

  function restart() {
    setLink(null);
    setExpired(false);
    setError("");
    setAttempt((n) => n + 1);
  }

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
          </p>

          <div className="mx-auto mt-4 flex h-56 w-56 items-center justify-center">
            {error || expired ? (
              <button
                type="button"
                onClick={restart}
                className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700"
              >
                Get a new code
              </button>
            ) : link ? (
              // Always black on white: many cameras cannot read an inverted code.
              <QRCodeSVG value={link} size={224} marginSize={4} title="QR code to open on your phone" />
            ) : null}
          </div>

          {error ? (
            <p role="alert" className="mt-4 text-sm text-red-700">{error}</p>
          ) : (
            <p role="status" className="mt-4 text-sm text-slate-600">
              {expired
                ? "That code ran out."
                : link
                  ? "Waiting for your photo..."
                  : "Making a code..."}
            </p>
          )}

          <p className="mt-2 text-xs text-slate-500">
            No sign-in needed on your phone. The code works once, for 10 minutes.
          </p>
        </div>
      </div>
    </div>
  );
}
