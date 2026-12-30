# 硬邦邦小站 + YxMod 宠物入口源码

本包包含新增的 C# 联机按钮、构建工具、模拟测试和本地精简版网页源码。不含第三方 YxMod 主体、游戏引擎、游戏二进制或线上服务器的部署环境。已安装的按钮默认访问原 WorkBuddy 分享站，并非本地站点。

## 修改小游戏
进入硬邦邦小站-精简版目录，用 Node.js 18+ 运行 `node server.js`，访问 http://localhost:3000 。前端代码在 web 下，修改后重启。详细说明见该目录 README.md。多人异地联机需部署到可共同访问的地址，支持 WebSocket。修改 PetEntry/CandyPet.cs 的 Site 后重新编译即可切换站点。

## 编译宠物入口（Windows x64，.NET Framework 4.x）
1. 从未修改的原始 YxModRelease-x64.zip（4985bee3）中取 Human_Data/Managed/Assembly-CSharp-firstpass.dll 放进 PetEntry。不要用已打补丁的 DLL。脚本会核对原始文件哈希。
2. 从 https://www.nuget.org/packages/Mono.Cecil/0.11.6 下载 NuGet 包，解压取 lib/net40/Mono.Cecil.dll 放进 PetEntry。
3. 在 PetEntry 目录用命令提示符执行 `build-pet.cmd "E:\steam\steamapps\common\Human Fall Flat"`，路径按本机替换。脚本读取 Unity 2017.4.13f1 游戏依赖，在本目录编译并运行模拟测试，不安装、不修改游戏。PetBuild.cs 给 Steam 回调增加一次初始化入口；PetTest.cs 使用模拟对象，不是实机测试。
4. 仅在匹配的 YxMod x64 环境使用。关闭游戏、备份后，将 out 内的两个 DLL 一起复制到游戏 Human_Data/Managed。不要复制其他中间文件。打开宠物管理面板，右上角出现联机按钮。更新可能覆盖入口。恢复时换回备份并移除新增的 CandyPet.dll。
