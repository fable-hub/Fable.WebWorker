import {themes as prismThemes} from 'prism-react-renderer';
import type {Config} from '@docusaurus/types';
import type * as Preset from '@docusaurus/preset-classic';

const config: Config = {
  title: 'Fable.WebWorker',
  tagline: 'Web workers for Fable without string paths',
  favicon: 'img/favicon.ico',
  url: 'https://fable-hub.github.io',
  baseUrl: '/Fable.WebWorker/',
  organizationName: 'fable-hub',
  projectName: 'Fable.WebWorker',
  trailingSlash: false,

  onBrokenLinks: 'throw',
  onBrokenAnchors: 'throw',
  markdown: {
    hooks: {onBrokenMarkdownLinks: 'throw'},
  },

  // Rspack (Docusaurus Faster) is off: its dev server spawns runaway workers after a hot update.
  future: {v4: {fasterByDefault: false}},

  i18n: {defaultLocale: 'en', locales: ['en']},


  presets: [
    [
      'classic',
      {
        docs: {
          routeBasePath: '/',
          sidebarPath: './sidebars.ts',
          editUrl: 'https://github.com/fable-hub/Fable.WebWorker/tree/main/docs/',
        },
        blog: false,
        theme: {customCss: './src/css/custom.css'},
      } satisfies Preset.Options,
    ],
  ],

  plugins: [
    // A worker chunk that depends on a shared chunk starts inside a promise, so an error while it loads
    // never reaches the page and the client cannot fall back. webpack also includes some exports of a
    // shared module only for the runtimes it finds using them, so a worker can get null for one.
    function workerChunks() {
      return {
        name: 'worker-chunks',
        configureWebpack(_config: unknown, isServer: boolean) {
          if (isServer) return {};
          return {
            optimization: {
              splitChunks: {
                cacheGroups: {
                  common: {chunks: (chunk: {name?: string | null}) => !/\.worker\.fs_/.test(chunk.name ?? '')},
                },
              },
            },
          };
        },
      };
    },
  ],

  themeConfig: {
    colorMode: {defaultMode: 'light', disableSwitch: false, respectPrefersColorScheme: true},
    navbar: {
      title: 'Fable.WebWorker',
      logo: {alt: 'fable-hub logo', src: 'img/fable-hub-logo.svg', href: '/'},
      items: [
        {type: 'doc', docId: 'getting-started', label: 'Getting started', position: 'left'},
        {type: 'docSidebar', sidebarId: 'recipes', label: 'Recipes', position: 'left'},
        {type: 'docSidebar', sidebarId: 'guides', label: 'Guides', position: 'left'},
        {type: 'docSidebar', sidebarId: 'api', label: 'API', position: 'left'},
        {href: 'https://github.com/fable-hub/Fable.WebWorker', label: 'GitHub', position: 'right'},
      ],
    },
    footer: {
      style: 'dark',
      links: [
        {
          items: [
            {label: 'GitHub', href: 'https://github.com/fable-hub/Fable.WebWorker'},
            {label: 'MIT license', href: 'https://github.com/fable-hub/Fable.WebWorker/blob/main/LICENSE'},
          ],
        },
      ],
    },
    prism: {
      theme: prismThemes.oneLight,
      darkTheme: prismThemes.vsDark,
      additionalLanguages: ['fsharp', 'bash', 'diff'],
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
