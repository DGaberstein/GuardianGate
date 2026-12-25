import { writeFileSync, mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// The relay serves the built app at /app/ (relay/public is its static files folder).
const relayPublic = resolve(__dirname, "../relay/public");

// Security headers for the app, read by Cloudflare from relay/public/_headers.
// No outside scripts; styles and fonts only from Google Fonts; the app talks only to its own relay.
const headers = `/app/*
  Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self' wss://api.guardiangate.gaberstein.dev wss://guardiangate-relay.dgaberstein.workers.dev; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'
  X-Content-Type-Options: nosniff
  Referrer-Policy: no-referrer
  Permissions-Policy: camera=(), microphone=(), geolocation=()
`;

// "vite build" makes the web app served by the relay at /app/.
// "vite build --mode native" makes the files for the installed phone app (Capacitor), which runs them from the phone.
export default defineConfig(({ mode }) => mode === "native" ? {
  base: "./",
  plugins: [react()],
  build: { outDir: resolve(__dirname, "dist-native"), emptyOutDir: true },
} : {
  base: "/app/",
  plugins: [
    react(),
    {
      name: "relay-headers",
      closeBundle() {
        mkdirSync(relayPublic, { recursive: true });
        writeFileSync(resolve(relayPublic, "_headers"), headers);
      },
    },
  ],
  build: { outDir: resolve(relayPublic, "app"), emptyOutDir: true },
});