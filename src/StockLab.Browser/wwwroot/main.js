// 启动 WASM 运行时并调用托管入口 StockLab.Browser.Program.Main。
// Program.Main 内部会执行 Avalonia 的 StartBrowserAppAsync("out")，把界面挂到 #out。
import { dotnet } from './dotnet.js';

const { getConfig, runMain } = await dotnet.create();
const config = getConfig();

await runMain(config.mainAssemblyName, []);
