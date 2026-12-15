# CloudSkyLite v1.0.1

**[v1.0.1 · 独立设置雨量和雪量](https://github.com/chris0214/CloudSkyLite/releases/tag/v1.0.1)**

在 CloudSkyLite Studio 的主云层开启「独立设置雨雪量」，即可在实时天空材质上分别调节雨量和雪量。

保留旧材质的天气行为。使用静态烘焙天空时，雨雪控制器无法从天空实时读取这两个数值。

由龙娘ChatGPT6.3Astra 协助DEBUG~爱你喵


> **[CloudSky](https://github.com/chris0214/CloudSky) 的 2.5D 轻量化地面视角分支** —— 专为 VRChat 世界打造的物理光谱大气、2.5D 真三维翻页雕刻云、24h 日夜交替、`M` 键可缩放手绘云图、地面动态云影与 Quest 静态 HDR 烘焙系统。

本项目全部代码、着色器、编辑器工具与程序化云图噪声采用 **MIT License**（见 [LICENSE](LICENSE) 与 [Assets/CloudSkyLite/LICENSE.txt](Assets/CloudSkyLite/LICENSE.txt)）。`CloudSkyLite` 不附带任何第三方观测天体数据包，所有程序化星空、银河与云图均为 100% 独立净室生成，全仓纯 MIT 开源。

---

## 实拍预览（Unity 2022.3.22f1 · BIRP · Linear）

| 晴空积云（15:00） | 绯红晚霞（18:00） | 清澈蓝调时刻（18:08） |
| :---: | :---: | :---: |
| ![晴空积云](Docs/Screenshots/01_FairCumulus.jpg) | ![绯红晚霞](Docs/Screenshots/02_CrimsonAfterglow.jpg) | ![清澈蓝调](Docs/Screenshots/03_BlueHour.jpg) |
| **极光星夜（23:12）** | **雨后双彩虹（16:27）** | **地面动态云影投射（零脚本）** |
| ![极光星夜](Docs/Screenshots/04_AuroraNight.jpg) | ![雨后双彩虹](Docs/Screenshots/05_AfterRainRainbow.jpg) | ![地面动态云影](Docs/Screenshots/06_GroundCloudShadows.jpg) |

---

## 为什么选择 CloudSkyLite（轻量化规格）

| 指标 | CloudSkyLite v1.0.1 |
| :--- | :--- |
| 适用管线 | Unity `2022.3.22f1` · Built-in Render Pipeline (BIRP) · **Linear 线性色彩空间** |
| 运行时 C# 脚本 | **`0`**（所有 `.cs` 仅位于 `Editor/`，100% VRChat SDK3 原生上传，无 Udon 依赖） |
| 3D 体积贴图 (`Texture3D`) | **`0`**（以 2D 平铺 `8×8` Z 切片三维花菜图集替代体积纹理） |
| D3D11 SM 5.0 采样器占用 | **`2 / 16`**（原生兼容 VR Single-Pass Stereo Instanced 与 VRChat 镜中画质分级） |
| 预烘焙贴图总大小 | **`7.77 MB`**（较 3D 体积云版 `~180 MB` 节省约 **95.7%**；`CloudLite_PaintMap.png` 仅 `3.4 KB`） |
| 核心扩展功能 | 类游戏 `M` 键可缩放 512×512 手绘战术云图 · 零脚本 CRT 地面动态云影 · 一键烘焙 Quest 静态 HDR 天空盒（`.exr`） |

---

## 快速使用教程

1. 使用 Unity `2022.3.22f1`（BIRP · 推荐 Linear 线性空间）打开你的 VRChat 世界工程，从 **Releases** 导入 `CloudSkyLite-BIRP-PC-v1.0.1.unitypackage`，或直接将本仓库的 `Assets/CloudSkyLite` 文件夹复制到工程的 `Assets/` 目录下。
2. 点击顶部菜单 **`Tools -> CloudSkyLite -> CloudSkyLite Studio`**。
3. 在圆角深色工作台中一键切换 **中 / 日 / EN** 语言与 **6 套核心视觉预设**（晴朗蓝天 / 晴空积云 / 绯红晚霞 / 清澈蓝调 / 极光星夜 / 雨后双虹）：
   - **24h 实时预览**：拖动常驻双主控条中的 **时刻 / 总云量** 或点击右侧 `▶`（快捷键 `Ctrl+Alt+P`），免进 Play 模式即可在 Scene 窗口实时预览昼夜与云层流动；
   - **类游戏 `M` 键可缩放手绘云图**：在 Studio 内按 **`M`**（或全局 `Alt+M`）呼出独立大地图，支持滚轮无级缩放（`1x ~ 16x`）、右键平移、右下角鹰眼小地图与实时雷达定位（`● 我的位置` / 视野扇区 / `◎ 视线落云点`），用 **R 挖晴空洞 / G 种积云 / B 堆浓云** 自由控制云层分布；
   - **地面动态云影投射**：在 **`云层日夜受光、空气透视与地面云影`** 卡片底部勾选开启，使用 `256×256 CustomRenderTexture` 驱动太阳平行光 `Light Cookie`，零脚本实时同步云量与风速；
   - **VRChat 零脚本发布 / Quest 离线烘焙**：点击底部 **`[一键发布 VRChat 天空材质]`** 按场景独立输出至 `Assets/CloudSkyLitePublished/<场景名>/`；如需支持 Quest 安卓一体机或极致省电大世界，可在 **`烘焙与发布`** 页一键离线烘焙 6 面体 `.exr` 静态 HDR 天空盒（`512 / 1024 / 2048`）。

> 更完整的快捷键、参数与烘焙说明请参阅 [Assets/CloudSkyLite/Documentation/USER_GUIDE_LITE.md](Assets/CloudSkyLite/Documentation/USER_GUIDE_LITE.md)。

---

## 设计灵感与算法参考文献（Credits & Technical References）

`CloudSkyLite` 继承自 [CloudSky](https://github.com/chris0214/CloudSky) 的工作流设计、云形美学与物理天穹体系，针对地面视角与轻量化显存进行了 2.5D 翻页雕刻架构重构。**本项目全部 HLSL/CG/Compute 着色器、编辑器工具与程序化纹理均为独立净室编写（Clean-Room Implementation），不包含任何商业插件的源码、材质节点或贴图资产。**

### 1. 核心架构与交互设计灵感
- **CloudSky (MIT)** —— 延续其圆角深色极简 Studio 工作台、中/日/英三语切换、24h 日月轨迹曲线与 VRChat 零脚本发布架构，并将其轻量化重构为 `0 Texture3D`、`2/16` 采样器、仅 `~7.8 MB` 显存占用的 2.5D 地面视角版本。
- **Ultra Dynamic Sky (Everett Gunther)** —— 灵感参考：`0 ~ 10` 单滑杆多参数联动云量曲线、支持原地生长演化的宏观云街场 + 纵向三通道 `CloudProfile LUT` + 花菜边缘侵蚀体系、俯视手绘云图（Cloud Paint）以及简洁直观的分段式控制面板设计。
- **HPVolumeCloud (AshenOneArt, MIT)** —— 光照参考：基于水滴扩散格林函数的前向散射积分（`hp_phi_fwd`）与柔和内部散射，消除厚积云内部发黑与边缘暗边问题。

### 2. 物理光谱大气与多重散射论文
- **Sébastien Hillaire (EGSR 2020)**, *A Scalable and Production Ready Sky and Atmosphere Rendering Technique* —— 64 方向斐波那契各向同性无限阶多重散射 LUT 与地平线加密 Sky-View 参数化（在 `CloudSkyLite` 中离线烘焙为 24h 光谱天穹图集）。
- **Eric Bruneton & Fabrice Neyret (EGSR 2008)**, *Precomputed Atmospheric Scattering* —— 地平线感知的非线性大气透射率 LUT 映射。
- **Bucholtz (1995) / Serdyuchenko et al. (2014) / Fernando García Liñán (Blender Spectral Sky, MIT)** —— 结合 CIE 1931 2° × ASTM G-173 连续四波段光谱正交求积，精确还原瑞利分子散射（含 King 去极化因子）与平流层 25 km 臭氧 Chappuis 吸收带的清澈「蓝调时刻（Blue Hour）」。
- **Johannes Jendersie & Eugene d'Eon (SIGGRAPH 2023)**, *An Approximate Mie Scattering Function for Fog and Cloud Rendering* —— HG-Draine 双瓣气溶胶米氏散射相函数。

### 3. 2.5D 翻页云噪声、曲面步进与光传输论文
- **Andrew Schneider / Guerrilla Games (SIGGRAPH 2015 / 2022 / 2023)**, *Horizon: Zero Dawn / Nubis Evolved / Nubis Cubed* —— Perlin-Worley 多频团块雕刻、2D 高空卷云丝缕以及弯曲云壳分层步进 + 5 步曲面二分云面锁定。
- **Robert Bridson et al. (SIGGRAPH 2007)**, *Curl-Noise for Procedural Fluid Flow* —— 周期性三维无散度旋度流体扭曲场（打包进 `8×8` Z 切片 2D 图集实现 0 `Texture3D` 翻页雕刻）。
- **Sébastien Hillaire (SIGGRAPH 2016)**, *Physically Based Sky, Atmosphere and Cloud Rendering in Frostbite* —— 多八度前/后向双瓣相位与消光衰减级数。
- **J. H. Joseph, W. J. Wiscombe & J. A. Weinman (JAS 1976)**, *The Delta-Eddington Approximation for Radiative Flux Transfer* —— 水滴强前向衍射尖峰分离与晚霞薄云镶金边透光近似。

### 4. 日月星辰、大气光学奇观与相机感知论文
- **Heinz Neckel & Dietrich Labs (Solar Physics 1994)** & **Þorsteinn Sæmundsson (1986)** —— 波长相关太阳光球临边昏暗与近地平线大气蒙气差折射。
- **Henrik Wann Jensen et al. (SIGGRAPH 2001)**, *A Physically-Based Night Sky Model* —— Lommel-Seeliger 月壤后向散射与月相/冷银蓝月光夜空散射模型。
- **Fritz Kasten & Andrew T. Young (Applied Optics 1989)** & **Walter Tape (1994)** —— 大气光学质量恒星低空色散闪烁与 41°+52° 零贴图解析双彩虹几何光学。
- **Lagarde & de Rousiers (SIGGRAPH 2014)**, **Haber et al. (ACM TOG 2005)** & **Jorge Jimenez (SIGGRAPH 2014)** —— 晨昏对数照度自动曝光、人眼暗视觉偏移与 Interleaved Gradient Noise 抗噪（配合零三角函数八面体 VR 双目稳定抖动）。
