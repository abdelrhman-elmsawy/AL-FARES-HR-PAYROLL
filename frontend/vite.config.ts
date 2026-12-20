import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  // The workspace lockfile contains a root-level React peer for hoisted
  // packages. Force every dependency (including lucide-react) to use the
  // frontend workspace's React 19 runtime to prevent mixed React elements.
  resolve: {
    dedupe: ["react", "react-dom"],
  },
  server: {
    port: 5173,
    proxy: {
      "/api": { target: "http://localhost:8080", changeOrigin: true },
      "/health": { target: "http://localhost:8080", changeOrigin: true }
    }
  }
});
