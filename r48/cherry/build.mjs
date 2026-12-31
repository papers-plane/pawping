import { build } from 'esbuild'
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
process.chdir(fileURLToPath(new URL('.',import.meta.url)))
await build({entryPoints:['monitor.mjs'],bundle:true,outfile:'bin/monitor.mjs',platform:'node',target:'node24',format:'esm',legalComments:'inline',banner:{js:`import { createRequire } from 'node:module';const require=createRequire(import.meta.url);`}})
const packages = JSON.parse(readFileSync('package-lock.json','utf8')).packages
const notices = []
for (const [path,info] of Object.entries(packages)) {
  if (!path || path.includes('@esbuild/') || path === 'node_modules/esbuild') continue
  notices.push(`${path.split('node_modules/').at(-1)} ${info.version} (${info.license})`)
  for (const file of readdirSync(path).filter(name=>/^(licen[cs]e|notice|copying)/i.test(name))) notices.push(readFileSync(`${path}/${file}`,'utf8'))
}
writeFileSync('bin/THIRD-PARTY.txt',notices.join('\r\n\r\n'))
