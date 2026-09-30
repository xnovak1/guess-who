// Starts the Angular dev server on the port Aspire assigns (PORT), falling back to 4200.
import { spawn } from 'node:child_process';

const port = process.env.PORT ?? '4200';
const args = ['serve', '--port', port, '--host', 'localhost', ...process.argv.slice(2)];

const child = spawn('ng', args, { stdio: 'inherit', shell: true });
child.on('exit', (code) => process.exit(code ?? 0));
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => child.kill(signal));
}
