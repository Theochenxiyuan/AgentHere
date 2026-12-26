# AgentHere website

The static Astro site lives alongside the Windows app. Use Node.js 24 and run the following commands in `website/`.

```powershell
npm ci
npm run dev
```

Open [the Chinese home page](http://localhost:4321/AgentHere/) or [the English page](http://localhost:4321/AgentHere/en/). Check and preview the production output with these commands.

```powershell
npm run check
npm run build
npm run preview
```

## Deployment

In the GitHub repository, select **Settings → Pages → Build and deployment → GitHub Actions**. The [website workflow](../.github/workflows/website.yml) builds on relevant pull requests and deploys `dist/` on matching changes to `main` or a manual run on `main`. It leaves the Windows release pipeline unchanged.

The default URL is `https://theochenxiyuan.github.io/AgentHere/`. For a custom domain, set the build environment variables `SITE_URL` to the origin and `BASE_PATH` to `/` in the workflow. Keep a trailing slash in the base path. Update the GitHub Pages domain and DNS separately.

## Maintenance

- Keep Chinese and English text together in `src/content.ts` and the shared Astro components. The version badge reads [Directory.Build.props](../Directory.Build.props). Both download buttons use the latest GitHub release.
- The six silent demo clips per language in `public/demo/` are from AgentHere Studio. They combine a rendered launcher with simulated sample windows. Each poster shows the first clip at 4.7 seconds. The site builds from these assets alone.
- Match each feature label and caption to the actions visible in its clip. When replacing `02-agents.mp4`, check that the overlay uses the current [agent shortcut](../src/AgentHere.Core/Config/LauncherShortcutMap.cs). The template order and the quality options in `03-templates.mp4` come from the [built-in templates](../src/AgentHere.Core/Config/DefaultConfigFactory.cs).
- The Explorer illustration uses landscape thumbnails under the [Unsplash License](https://unsplash.com/license). The source for each file is `https://images.unsplash.com/photo-<filename without .jpg>`. Agent and GitHub marks come from [Lobe Icons](https://github.com/lobehub/lobe-icons). Their trademarks belong to their respective owners.
- Refresh the two `public/share-*.jpg` social cards after a major visual change. They are 1200 × 630 captures of the localized hero.
