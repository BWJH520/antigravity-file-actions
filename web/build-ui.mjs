import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import esbuild from 'esbuild';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const templatePath = path.join(__dirname, 'template.html');
const cssPath = path.join(__dirname, 'src', 'styles.css');
const entryPath = path.join(__dirname, 'src', 'main.ts');
const outPath = path.join(__dirname, '..', 'ui', 'app.html');

const bundleResult = await esbuild.build({
  entryPoints: [entryPath],
  bundle: true,
  minify: true,
  format: 'iife',
  platform: 'browser',
  target: ['es2020'],
  write: false,
  legalComments: 'none',
});

const js = bundleResult.outputFiles[0].text;
const css = fs.readFileSync(cssPath, 'utf8');
const template = fs.readFileSync(templatePath, 'utf8');

const html = template
  .replace('/*__STYLES__*/', () => css)
  .replace('/*__SCRIPT__*/', () => js);

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, html, 'utf8');
console.log(`Built ${outPath} (${(Buffer.byteLength(html, 'utf8') / 1024).toFixed(1)} KB)`);
