// Serves the frontend of the current directory with a chosen backend: node vite-dev.mjs <port> <backend port>
import { createRequire } from 'node:module'
import { pathToFileURL } from 'node:url'

const [port, backendPort] = process.argv.slice(2)
const vitePath = createRequire(`${process.cwd()}/package.json`).resolve('vite')
const { createServer } = await import(pathToFileURL(vitePath))
const server = await createServer({
  server: {
    host: '127.0.0.1',
    port: Number(port),
    strictPort: true,
    proxy: { '/api': `http://localhost:${backendPort}` },
  },
})
await server.listen()
console.log(`http://127.0.0.1:${port}`)
