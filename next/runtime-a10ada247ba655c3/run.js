import { dotnet } from './_framework/dotnet.js';

let runtime;
let queue = Promise.resolve();

async function start() {
  const host = await dotnet.withConfig({ loadAllSatelliteResources: true }).create();
  const { Program } = await host.getAssemblyExports(host.getConfig().mainAssemblyName);
  return Program;
}

// Preserve the ordering of user input, including asynchronous save callbacks.
function enqueue(invoke) {
  const result = queue.then(async () => {
    const program = await (runtime ??= start());
    return JSON.parse(await invoke(program));
  });
  queue = result.catch(() => {});
  return result;
}

export function run(options = {}) {
  const input = JSON.stringify(options);
  return enqueue(program => program.Run(input));
}
