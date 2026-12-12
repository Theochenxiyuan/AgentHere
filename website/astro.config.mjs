import { defineConfig } from 'astro/config';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  site: process.env.SITE_URL ?? 'https://theochenxiyuan.github.io',
  base: process.env.BASE_PATH ?? '/AgentHere/',
  trailingSlash: 'always',
  vite: { plugins: [tailwindcss()] },
});
