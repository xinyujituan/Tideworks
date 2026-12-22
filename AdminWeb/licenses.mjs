import { readFile, readdir, writeFile } from 'node:fs/promises'

// Browser runtime dependencies only. CLI-only QR renderers and build tools are absent from dist.
const packages = [
  'vue', '@vue/runtime-core', '@vue/runtime-dom', '@vue/reactivity', '@vue/shared',
  '@lucide/vue', 'qrcode', 'dijkstrajs'
]
const notices = ['潮界工事 · 运营中心\n\n登录插画、标识及图表由本项目原创。以下是浏览器构建物所用依赖的版权和许可声明。']
for (const name of packages) {
  const dir = new URL('./node_modules/' + name + '/', import.meta.url)
  const pkg = JSON.parse(await readFile(new URL('package.json',dir),'utf8'))
  const file = (await readdir(dir)).find(f=>/^licen[cs]e(\.md|\.txt)?$/i.test(f))
  if (!file) throw new Error('缺少许可文件 ' + name)
  const license = await readFile(new URL(file,dir),'utf8')
  notices.push(name + ' ' + pkg.version + '\n\n' + license.trim())
}
await writeFile(new URL('public/THIRD-PARTY-NOTICES.txt',import.meta.url), notices.join('\n\n' + '='.repeat(68) + '\n\n') + '\n')
