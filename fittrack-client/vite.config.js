import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { VitePWA } from "vite-plugin-pwa";
// /api isteklerini backend'e aynı origin'den geçir: oturum çerezi SameSite=Strict ve
// CORS kapalı olduğu için arayüz ile API tarayıcı gözünde aynı adreste olmalı.
// 127.0.0.1 (localhost değil): Windows'ta localhost önce IPv6'ya gider, Kestrel IPv4 dinler.
export default defineConfig({
    plugins: [
        react(),
        // Yalnız uygulamanın kabuğu (js, css, yazı tipi) cihazda tutulur. API cevapları service worker'a
        // girmez; onları src/offline yönetir (oturum kapanınca silinmeleri gerekiyor).
        VitePWA({
            registerType: "autoUpdate",
            injectRegister: "script-defer", // ayrı dosya: CSP satır içi betiğe izin vermiyor; açık sayfayı da yenilemez
            manifestFilename: "manifest.json", // .webmanifest uzantısını her sunucu tanımıyor
            includeAssets: ["favicon.svg", "theme-init.js", "icons/apple-touch-icon.png"],
            manifest: {
                id: "/",
                name: "FitTrack",
                short_name: "FitTrack",
                description: "Beslenme, antrenman ve kilo takibi",
                lang: "tr",
                start_url: "/",
                scope: "/",
                display: "standalone",
                background_color: "#f3f3f8",
                theme_color: "#f3f3f8",
                icons: [
                    { src: "/icons/icon-192.png", sizes: "192x192", type: "image/png" },
                    { src: "/icons/icon-512.png", sizes: "512x512", type: "image/png" },
                    { src: "/icons/icon-maskable-512.png", sizes: "512x512", type: "image/png", purpose: "maskable" },
                ],
                shortcuts: [{ name: "Antrenman", url: "/antrenman" }, { name: "Beslenme", url: "/beslenme" }],
            },
            workbox: {
                globPatterns: ["**/*.{js,css,html,woff2}"],
                navigateFallback: "/index.html",
                navigateFallbackDenylist: [/^\/api\//, /^\/health/],
                cleanupOutdatedCaches: true,
            },
        }),
    ],
    server: {
        proxy: {
            "/api": { target: "http://127.0.0.1:5000", changeOrigin: false },
        },
    },
});
