# 高松灯企鹅桌宠

《Probably Stolen》的店铺桌面陪伴模组：一只高松灯企鹅在柜台上走动、被点击、被拖动，帮你鉴定客人带来的商品并说话；拥有自己的窝、食物栏、卡路里循环和收养流程。0.19.2 起，改造体顾客进门时会先被企鹅认出来并发出警告。

- 游戏：Probably Stolen（Steam App ID 4348910）
- 加载方式：游戏原生 `IMod` / `ModLoader`，不依赖 MelonLoader、BepInEx 或 Harmony 之外的框架
- 当前版本：0.19.2
- 变更记录：[更新说明.txt](更新说明.txt)

## 功能

- 店铺桌面企鹅：八方向走路、漫游、拖动挣扎、回窝、点击互动
- 商品鉴定：新客商品、每日桌面、放大镜手动检查；真/假/异常/无法判断分列
- 鉴定表现：物品红框和箭头、企鹅走到物品旁并面向它、部位级问题、建议报价
- 改造体鉴别：新顾客进门静默检查，只有改造体会触发“一眼丁真／义眼丁真”警告；警告优先于该顾客的商品鉴定
- 窝与居民：原版 `animal_cage` 代理、40 格食物栏、居民卡、企鹅窝说明书
- 卡路里：每日消耗、自动进食、睡眠/唤醒、丢失与恢复
- 收养与商人：初见、收养长文本＋原声、电话联系人 7288、商人高松灯
- 语音：气泡文本按片段词典配音；没有词典时静音，不影响游戏
- 文本：共享三库＋角色覆盖层，可在 `assets/Text/` 中扩展

## 安装（玩家）

1. 订阅 Steam Workshop 物品，或在 `Mods\takamatsu_pet\` 放入发布包内容（`manifest.xml` 必须在文件夹根目录）。
2. 启动游戏，在 Mods 菜单启用；首次启用会提示 `files` 权限（读取模组自己的文本/语音/贴图）。
3. 修改后需要重启游戏；游戏的原生加载器不支持热重载。

## 构建（源码）

要求：.NET SDK 8、已安装 Probably Stolen。

1. 指定游戏目录（不会写死任何机器路径）：
   - 设置环境变量 `PS_GAME_DIR` 指向 `...\Probably Stolen`，或
   - 构建时传 `-p:ProbablyStolenDir="...\Probably Stolen"`。
2. 构建：
   ```text
   dotnet build src/TakamatsuPet.csproj -c Release -p:ProbablyStolenDir="C:\path\to\Probably Stolen"
   ```
3. 产物：`src/bin/Release/netstandard2.1/TakamatsuPet.dll`。
4. 组装模组包：把 `manifest.xml`、DLL、`Text/`、`Textures/`、`Books/`、`Sounds/` 放在同一文件夹，`manifest.xml` 在根目录。

> 开发工作副本可在 `src/GamePath.props` 里放自己的游戏路径；该文件已加入 `.gitignore`，不会进入源码包。

> `tools/check_static.py` 还会检查 `docs/美术` 原图和 `assets/Sounds/voice` 片段；源码仓库为控制体积没有附带这两类生成/第三方资源，完整静态回归请在带完整资源的发布工作副本里跑。

## 资源说明

- `assets/Text/`：对话与文本池（共享库＋角色覆盖层）
- `assets/Textures/`：桌面帧、窝、居民卡
- `assets/Books/`：企鹅窝说明书数据
- `assets/Sounds/`：点击、咕咕嘎嘎、收养原声等；源码仓库不附带音频，完整发布包才有
- `assets/Sounds/voice/`：片段语音词典与 clips；同样不在源码仓库中
- 语音可用 `tools/voice_tts.py` 配合 **IndexTTS-2.5** 和参考音频重新生成；贴图可用 **ComfyUI / ComfyFlash** 生成姿势图，再用 `tools/ingest_holopix.py`、`tools/build_frames.py` 重建。

## 目录

```text
src/                    C# 源码（原生 IMod）
tools/                  构建、抠图、TTS、静态回归脚本
assets/Text/            文本库
assets/Textures/        游戏贴图
assets/Books/           说明书数据
manifest.xml            模组清单
THIRD_PARTY.md          第三方素材声明
更新说明.txt            版本变更记录
```

## 开发文档

工具链、资源重建、F8 诊断历史、打包和排错见 [docs/开发与工具.md](docs/开发与工具.md)。

## 第三方素材

角色与音频来源见 [THIRD_PARTY.md](THIRD_PARTY.md)。

## 许可

本仓库未附开源许可证；除非作者另行书面说明，代码与自制素材保留所有权利。第三方素材遵循其各自许可证。