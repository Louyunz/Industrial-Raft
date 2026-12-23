# Industrial Raft 未配音建筑程序化音频声学研究与特征参考

> 本文档整理了 Industrial Raft 剩余 17 个未配音建筑的物理发声机制、实测声学频谱特征与程序化 DSP 合成蓝图，所有参数与模型均参照公开的声学论文、工程测量报告与程序化音频经典专著，用于指导后续 Python 离线合成脚本编写与频谱图验收。

---

## 1. 通用程序化合成工程规范（经学术文献审计与修订）

对比项目早期脚本（`generate_engine_audio.py`、`generate_radar_terminal_audio.py`、`generate_cation_cannon_audio.py`）与程序化音频/游戏音频权威文献（[R17]–[R22]），确立以下修订后的统一工程规范：

1. **统一采样率与声道规范（纠正混用 44.1/48 kHz 与 3D 立体声浪费）**：
   - 全项目统一使用 **48 kHz / 16-bit PCM WAV**（与 FMOD/Unity 内部 DSP 混音管线一致，避免 44.1 kHz 实时重采样开销）。
   - **所有 3D 空间化建筑音效必须导出为单声道（Mono）**（此前雷达终端脚本导出 Stereo WAV 再送入 FMOD 3D 属于声道冗余与声像劣化）[R22]；仅 2D 非空间化全屏音效（如阳离子炮冲击帧、纯 UI 提示）使用立体声。
2. **滤波器因果性区分（纠正对瞬态使用零相位 FFT 滤波导致的前置振铃）**：
   - **稳态周期 Loop**：使用零相位周期 FFT 滤波（`fft_bandpass_periodic`）与周期噪声生成，且所有周期性谐波/脉冲频率严格取循环总时长 $T$ 的整数倍周期，保证首尾相位连续零爆音。
   - **所有非周期瞬态/冲击/启停音效**：严禁对已成型脉冲直接做零相位 FFT 滤波（会产生非因果 Pre-ringing，削弱起音锐度），必须使用**因果最小相位滤波器（Causal Minimum-Phase IIR / Butterworth SOS `sosfilt`）** [R20]。单发瞬态尾部继续保持余弦平方淡出并硬置零。
3. **物理模态合成（纠正“一刀切禁用正弦模态”）**：
   - “陶瓷碗/风铃”伪影的根源是**过少谐波模态 + 过高 $Q$（衰减过长）**，而非模态合成本身 [R18][R19]。
   - **金属壳体、漏斗、碎石、滚筒撞击**应采用**高阻尼非谐模态组（Modal Bank，$Q \in [5, 25]$，高频衰减率 $d_i$ 显著大于低频）+ 宽带接触摩擦激励** [R18][R19]；纯塑料/橡胶微动开关则以宽带冲击噪声为主。
4. **混合程序化架构与防听觉疲劳（纠正短 Loop 烘焙随机事件与多实例同相抵消）**：
   - **底层稳态 + 上层随机事件解耦**：不要把电弧重燃、大块矿石裂解、继电器滴答等显著事件硬烘焙进 3–4 秒短 Loop（否则听 3 遍即察觉重复并产生听觉疲劳）[R17][R21]。底层 Loop 延长至 **6–10 秒**且仅保留平稳连续纹理；显著随机瞬态离线生成 3–5 个变体短 WAV，由 C# 运行时按泊松间隔 + 微调音高/音量触发（兼顾低 CPU 占用与无限不重复质感 [R17]）。
   - **多实例去同步与并发上限**：FMOD 启动循环声源时必须随机化初始播放位置（`channel.setPosition(randomMs)`）并施加微小实例级音高偏移（±1.5%–3%），防止多台同型号机器产生**梳状滤波（Comb Filtering / Phasing）**；对传送带、加工机等集群建筑设置同类最大同时发声数上限（3–4 路最近实例）。
5. **感知响度标准（纠正仅靠无加权 RMS 与峰值限幅）**：
   - 无加权 RMS 无法反映人耳等响曲线（3 kHz 啸叫在同等 RMS 下听感远响于 100 Hz 嗡鸣）。资产导出统一采用 **ITU-R BS.1770 K-加权感知响度（LUFS）** 与 **True Peak ≤ -1.0 dBTP**（4x 过采样防 DAC 削波）[R21]。
   - 资产按类别维持一致的健康响度，最终相对音量层级交给 FMOD 运行时混音与 VCA 控制，游戏整体混音锚定约 **-23 / -24 LUFS**。
6. **客观指标 + 主观听觉双轨验收（补齐仅看频谱图的盲区）**：
   - 除生成声谱图（Spectrogram）排查直流偏移、尾噪拖尾与异常孤立亮线外，脚本应自动打印 **Integrated LUFS、True Peak (dBTP)、Crest Factor、Spectral Centroid 与 Loop 首尾接缝差分**，并结合 HTML 试听页进行单机与多实例叠加 A/B 听评 [R17]。

---

## 2. 权威参考文献与核心声学物理模型

| 编号 | 文献 / 专著 | 来源 / 年份 | 核心声学结论与可复用物理模型 |
| :--- | :--- | :--- | :--- |
| **[R1]** | Andy Farnell, *Designing Sound* | MIT Press, 2010 | 程序化音效物理建模权威教材：涵盖电机旋转、开关瞬态、电弧放电、液体/水流与共振腔体合成框架。 |
| **[R2]** | Perry R. Cook, *Real Sound Synthesis for Interactive Applications* / *The Sonification Handbook* (PhISEM) | CRC Press, 2002 / 2011 | **PhISEM（Physically Informed Stochastic Event Modeling）**：通过伪随机泊松触发叠加微粒碰撞脉冲（grains），模拟矿石、碎石、砂砾碰撞与下落声。 |
| **[R3]** | *Honda R&D Technical Review* Vol. 33-1（高压电磁接触器声学研究） | Honda R&D | 电磁铁吸合/释放声以铁芯撞击宽带低中频（150–700 Hz，占 60–72% 能量）为主，叠加 780–2400 Hz 钢件干脆撞击（衰减 4–5.5 ms）与 2500–6500 Hz 触点闭合轻响（<2 ms）。 |
| **[R4]** | *Condition Assessment of Power Circuit Breakers Based on Machine Learning* / *High Voltage Circuit Breaker Fault Detection* | TechRxiv / MDPI *Energies* | 断路器操作声本质是非平稳多冲击序列：$Y(t) = \sum_k X_k h(t - t_k) + N(t)$，各相弹簧/触头存在 3.5–8 ms 级微时差，形成复合机械咔嗒-沉闷落锁声。 |
| **[R5]** | *Identification of Dominant Noise Sources in a Diesel Power Group* / *Generator Exhaust Silencers* | DEGA / ICA 2019 | 四冲程内燃发电机排气脉冲由**点火频率**主导：$f_{\text{fire}} = \frac{n \cdot z}{120}$（$n$ 为转速 RPM，$z$ 为气缸数），基频及前几阶谐波集中在 63–250 Hz 倍频程，排气噪声主导 4 kHz 以下频段。 |
| **[R6]** | *Vibration and Noise Characteristics of an Inverter for Electric Vehicle Application* | Extrica / ResearchGate, 2023 | 电力电子（逆变器/储能/电容）声学噪声来自三大物理机制：**洛伦兹力**（母排）、**磁致伸缩**（电感/扼流圈）、**电致伸缩**（MLCC/薄膜电容）；在开关频率（5–15 kHz）及其与电频率组合的边带出现尖锐窄带峰，且声压级随 RMS 电流增大而上升。 |
| **[R7]** | *BankSnoop* (ACM MobiCom '23) & *WISERS* (PolyU) | ACM MobiCom, 2023 | 无线/磁感应充电线圈啸叫（Coil Whine）由安培力/麦克斯韦应力引起：$F_p(t) = N_p \Phi_p(t) I_p(t) L_p \propto B^2(t)$，电流变化直接调制啸叫振幅与频率，高频可听啸叫位于人耳敏感区（2–5 kHz 及以上）。 |
| **[R8]** | *New Arc Stability Index for Industrial AC Three-Phase Electric Arc Furnaces Based on Acoustic Signals* | PMC7730989, 2020 | 三相工业电弧炉具有强烈工频及倍频谐波；**1–12 kHz** 频段声学能量表征电弧稳定性：固态熔化初期电弧不稳定，1–12 kHz 充满剧烈宽带噼啪与电弧重燃瞬态尖峰；转入熔融稳态后 1–12 kHz 能量显著回落，低频嗡鸣更稳定。 |
| **[R9]** | *Noise Assessment of Stone/Aggregate Mines* (CDC/NIOSH) & *Protection from Noise in Control Rooms of Ore Handling* & *Effect of Aggregate Type on Noise Characteristics* | CDC Stacks / JMMF 2025 / PMC13304372 | 颚式与双辊破碎机声压级高达 90–105+ dB(A)，能量覆盖全频段，**1–6 kHz**（尤其 3–6 kHz）岩石脆性断裂与金属摩擦极强，同时伴随破碎力周期波动带来的低频机械压榨轰鸣。 |
| **[R10]** | *Real-time Slurry Characteristic Analysis during Ball Milling* & *Noise Control Concepts for a Longwall Cutting Drum* | *J. Asian Ceram. Soc.* 2022 / CDC Stacks 2025 | 湿法矿浆介质会显著衰减 **0–7 kHz** 的硬质撞击声（矿浆衰减大于清水），**3–4 kHz** 与矿浆粘度强负相关；旋转滚筒结构辐射主要集中在 **62.5–2000 Hz**（500–1427 Hz 为弯曲/切向激励主峰）。 |
| **[R11]** | *Improved Water Sound Synthesis using Coupled Bubbles* (Stanford) & *Sounding Liquids* (UNC) | ACM TOG 2023 / UNC | 液体气泡发声遵循 **Minnaert 共振公式** $f_0 = \frac{1}{2\pi R}\sqrt{\frac{3\gamma P_0}{\rho}}$，单气泡冲激响应为阻尼正弦 $p(t) = A_0 \sin(2\pi f(t)t)e^{-\beta_0 t}$（气泡上升接近水面时频率微上扫）；大量气泡形成**耦合气泡群**时，最低集体模态下移为 $f_0 / N^{1/3}$，产生浑厚翻滚水声。 |
| **[R12]** | *Oxygen versus Hydrogen Bubble Dynamics during Water Electrolysis* | *PRX Energy*, 2025 | 水电解在阴极析氢（HER）与阳极析氧（OER）产生微米至毫米级微气泡毯（microbubble carpet），高电流密度下持续密集析出微气泡，声学表现为高密度细碎嘶嘶声（高频微气泡破裂）叠加低沉直流整流嗡鸣。 |
| **[R13]** | *Analysis and Distribution of Conveyor Belt Noise Sources* & *The Acoustic Camera as a Tool to Identify Belt Conveyor Noises* | MDPI *Sustainability* 2021 / *J. Sustain. Mining* 2020 | 实测工业传送带三大声源：**驱动系统与减速机** 22–1000 Hz（主峰 ~852 Hz）、**托辊轴承滚动** 1570–1581 Hz、**尾轮/皮带摩擦与跑偏** 2508–2544 Hz，以及驱动电机高频电磁峰（~8004 Hz）。 |
| **[R14]** | *Effect of Ferrite Core Modification on Electromagnetic Force in Induction Cooktops* & *Analysis of the Acoustic Noise Spectrum of Domestic Induction Heating Systems* | MDPI *Energies* 2024 / IEEE TIE 2018 | 电磁炉逆变开关基频在超声区（23.7–45.0 kHz），但因工频（50/60 Hz）包络调制产生 $B^2$ 电磁激振力，导致可听噪声在 **100/120 Hz 及其倍频** 出现显著尖峰，叠加锅底铁磁振动蜂鸣、低功率继电器滴答声与散热风扇风噪。 |
| **[R15]** | *Fast Prediction of Broadband and Tonal Noise of Electronics-Cooling Axial Fans* & *Investigation of Aeroacoustic Properties of Low-Pressure Axial Fans* | ResearchGate 2026 / AIAA | 电子设备轴流散热风扇由两部分组成：**离散单音**（叶片通过频率 $\text{BPF} = \frac{\text{RPM} \times N_{\text{blades}}}{60}$ 及其二次谐波）+ **宽带湍流噪声**（前缘低频湍流 + 尾缘高频边界层散射）。 |
| **[R16]** | *Experimental Study on Characteristics of Self-Excited Oscillation Water Jet* & *Prediction of Turbulent Jet Mixing Noise* | Extrica 2017 / NASA | 喷嘴水射流包含喷口湍流宽带嘶嘶声（1–10 kHz）、自激振荡水压脉冲（~1021–2342 Hz 频段峰值）以及液滴离散撞击作物/甲板的细密沙沙声。 |
| **[R17]** | D. Menexopoulos, P. D. Pestana & J. D. Reiss, *The State of the Art in Procedural Audio* | *Journal of the Audio Engineering Society (JAES)*, 71(12), 2023 | 程序化音频权威综述（系统筛选 712 篇文献）：总结机器声与接触声的合成范式、离线/混合架构的 CPU-内存权衡，以及“客观声学特征 + 主观听觉对比”双轨评估标准。 |
| **[R18]** | K. van den Doel, P. G. Kry & D. K. Pai, *FoleyAutomatic: Physically-Based Sound Effects for Interactive Simulation and Animation* | *ACM SIGGRAPH*, 2001 | 奠定刚体物理建模模态合成（Modal Synthesis）标准：$M=\{f, d, A\}$，通过非谐共振频率与频率相关阻尼率还原金属/石块撞击与滚动/摩擦音色。 |
| **[R19]** | J. N. Chadwick, S. S. An & D. L. James, *Harmonic Shells: A Practical Nonlinear Sound Model for Near-Rigid Thin Shells* | *ACM SIGGRAPH*, 2009 | 揭示薄壳金属（料斗、炉壳、铁皮）大冲击时的非线性模态耦合机制，解释为何单纯少模态线性正弦会产生失真振铃。 |
| **[R20]** | *Analysis, Modelling, and Synthesis of Everyday Impact Sounds* (Minimum-Phase Reconstruction) | Univ. of Surrey, 2011 | 证明瞬态冲击音效必须保持因果最小相位特性，避免零相位频域滤波引入非因果前置振铃（Pre-ringing）导致起音发软。 |
| **[R21]** | ITU-R BS.1770 / EBU R128 & M. Fritsch, T. Summers, *Creating and Programming Game Music* | ITU / EBU / Cambridge Univ. Press, 2021 | 确立 K-加权感知响度（LUFS）与 True Peak（≤ -1.0 dBTP）游戏混音标准（主机/PC 约 -23/-24 LUFS），以及循环音频通过持续微变与分层避免听觉疲劳的原则。 |
| **[R22]** | *3D Sound Spatialization with Game Engines* & R. O. Duda, *A Structural Model for Binaural Sound Synthesis* | *Virtual Reality*, 2022 / IEEE | 3D 空间化（HRTF / 中间件点声源衰减）要求输入干声为单声道（Mono），立体声资产用于 3D 点声源既浪费内存又破坏精确声像定位。 |
| **[R23]** | *Fault diagnosis of HVCB via the subtraction average based...* (72.5 kV CT126 弹簧操动机构) | PMC11603140, 2024 | 实测高压断路器结构振动主频段为 3–5 kHz，而**空气辐射声学信号主频段集中在 0–3 kHz**，厚重中低频与开关柜钢体辐射是高压断路器区别于小型继电器的关键。 |
| **[R24]** | *Online Measurement Method for Circuit Breaker Mechanical–Time...* (10 kV 弹簧储能真空断路器) & Yuan et al. | MDPI *Energies* 18(1):24, 2024 / PolyU 2024 | 实测弹簧机构**合闸时间平均 45.21 ms**（大型机构约 60 ms），**分闸/跳闸时间平均 29.43 ms**（预储能分闸弹簧释放显著更快、更猛烈）。 |
| **[R25]** | *High Voltage Circuit Breaker Fault Detection Using Vibration and Acoustic Signals* (230 kV AREVA GL315) & *Time-Frequency Multi-Characteristics of Acoustic Signal* (12 kV ZN65-12) | MDPI *Energies* 19(17):4108 / Extrica 22728 | 合闸由合闸弹簧驱动三相连杆（相间微时差 3.5–8 ms）重击限位并同时给分闸弹簧储能；分闸由分闸弹簧高速释放撞入**液压油缓冲器（Oil Dashpot）**，有效声学瞬态与柜体余振持续 0.06–0.36 s。 |
| **[R26]** | *A Non-Invasive Circuit Breaker Arc Duration Measurement Method...* (7.2 kV VCB) | MDPI *Energies* 16(18):6551, 2023 | 带载分断瞬间触头分离起弧至熄弧约 4–8 ms，产生短促高压电弧爆裂前锋与灭弧室气体膨胀冲击波。 |

---

## 3. 17 个未配音建筑逐项声学特征与合成蓝图

### 3.1 共享基础交互音效库（跨多建筑复用）
在为各建筑生成专属运转 Loop 之前，建议先抽取 1 套共享物理交互瞬态，供所有加工机面板（`InstrumentInteractNode`）与电力开关复用，保持工业质感统一：
- **高压断路器合闸（“铛”）vs. 跳闸/分闸（“砰”）**（参考 [R4][R18][R19][R23]–[R26]；注意小型 EV 接触器 [R3] 仅用于储能/电磁炉内部小继电器“嗒”，不适用于主断路器）：
  - **合闸（“铛”，总长 ~0.65 s）**：45 ms 级多阶段弹簧操动机构（掣子解锁 → 三相 3.5–6 ms 连杆推进 → 44 ms 主触头闭合与重型钢架撞击限位块），主能量集中在 **0–3 kHz** [R23]，由低中频重锤下扫（145→58 Hz）+ 厚钢非谐模态群（240–2400 Hz，$Q \in [12, 26]$，低频余振 140–210 ms、高频快速衰减）构成厚重金属冲击“铛”感，尾随极短暂 100/200 Hz 铁芯受电涌流微嗡。
  - **跳闸/分闸（“砰”，总长 ~0.55 s）**：更快的 ~18–29 ms 预储能分闸弹簧脱扣 [R24] + 4–8 ms 灭弧室电弧开断爆裂前锋 [R26] + 高能量低频气压冲击波（195→42 Hz 急促下扫 + 60–1650 Hz 宽带闷爆）撞入**液压油缓冲器** [R25]，油压高阻尼（低 $Q \in [4.5, 8.5]$，短衰减 30–60 ms）吸收金属长鸣，形成干脆震撼的爆发式“砰”。
- **旋钮切档 / 急停拍下与复位**（参考 [R3][R4]）：旋钮为 3–5 ms 短促棘轮宽带噪声（1.2–3.8 kHz）+ 180 Hz 面板闷响；急停拍下为重弹簧锁止声（低频 120–450 Hz 占比高），复位为干脆弹簧回弹声。
- **加水 / 投料 / 拾取成品**：加水采用低密度 Minnaert 气泡簇 + 500–2500 Hz 倾倒水流噪声 [R11]；投料/拾取采用极短金属/矿石颗粒 PhISEM 碰撞 [R2]。

---

### 3.2 矿石加工产线（4 个）

#### 1. 工业粉碎机（`IR_Placeable_OreCrusher`）
- **需要音效**：`start`（启动加速）、`loop_idle`（空转双辊）、`loop_crush`（破碎加工，支持 0.6x/1.0x/1.5x 音高/速率联动）、`stop`（停机惰转）。
- **物理机制与参考文献**：双辊齿轮驱动低频轰鸣 + 矿石受压脆性断裂与颗粒挤压（PhISEM 随机微粒事件）[R2][R9]。
- **核心频谱特征**：
  - 驱动与双辊机械基频：60–240 Hz 齿轮啮合与机架振动，叠加 120–450 Hz 宽带粉噪。
  - 破碎挤压与碎石瞬态：1–6 kHz（尤其 2.5–5.5 kHz）高密度泊松随机短脉冲（持续 1.5–8 ms），随双辊转速呈现周期性振幅包络调制（AM 调制频率 2–5 Hz）。
- **DSP 合成策略**：底层用周期粉噪 + 齿轮谐波做无缝 Loop；破碎层用泊松触发的带通噪声脉冲 + 极短下扫石块裂解声（无长尾正弦），并用慢速 LFO 模拟双辊咬合矿石的周期性重压感。

#### 2. 工业电弧炉（`IR_Placeable_ElectricArcFurnace`）
- **需要音效**：`start`（电极引弧起弧）、`loop_melt`（三相电弧高温冶炼）、`stop`（断弧冷却余响）、`explosion`（过载炸炉 `FurnaceExplosionVfx` 专属爆炸）。
- **物理机制与参考文献**：三相石墨电极 50/60 Hz 交流电弧放电、热等离子体膨胀湍流、炉内金属液沸腾 [R1][R8]。
- **核心频谱特征**：
  - 强烈工频倍频嗡鸣：100 Hz / 200 Hz / 300 Hz（三相整流特性含显著 300 Hz 脉动），占低频主体，带轻微随机相位抖动模拟电弧长度波动。
  - 1–12 kHz 电弧不稳噼啪层 [R8]：高波峰因数（Crest Factor）的宽带火花脉冲与随机“重燃（arc restart）”爆发，体现电弧在固态/半熔态矿料间跳跃的狂暴感。
  - 过载炸炉：超低频冲击波（30–120 Hz 快速下扫）+ 炉膛金属撕裂噪声（600–3500 Hz）+ 飞溅熔渣嘶嘶声（4–10 kHz）。
- **DSP 合成策略**：锯齿/削波工频谐波经软饱和模拟变压器与电弧柱非线性；叠加稀疏泊松触发的高压电弧噼啪脉冲（1.5–10 kHz，衰减 2–15 ms）与 300–1200 Hz 热对流轰鸣。

#### 3. 工业洗矿磁选机（`IR_Placeable_OreWasher`）
- **需要音效**：`start`（水泵与滚筒启动）、`loop_wash`（湿法调浆与永磁滚筒旋转）、`stop`（停机沥水）。
- **物理机制与参考文献**：旋转永磁筒（62.5–2000 Hz 机械辐射）+ 矿浆流体搅拌阻尼（衰减硬质高频）+ 大规模耦合气泡群翻滚 [R10][R11]。
- **核心频谱特征**：
  - 滚筒与减速机底层：80–600 Hz 柔和机械滚动与 500–1400 Hz 壳体低阻尼宽带声 [R10]。
  - 矿浆流体与耦合气泡层：相比干法粉碎机，3–7 kHz 尖锐硬撞击被矿浆大幅衰减 [R10]；取而代之的是 250–1800 Hz 湿润浑厚的翻滚水声（由耦合气泡群低频模态 $f_0/N^{1/3}$ 与 2–4 Hz 旋转拨片拍水包络驱动 [R11]），以及少量 1.5–4 kHz 细碎水花声。
- **DSP 合成策略**：周期性拍水包络调制带通水流噪声（300–2500 Hz）+ 随机 Minnaert 气泡上扫脉冲（$R \in [1.5, 6]\,\text{mm}$ 对应 550–2200 Hz）+ 低沉滚筒电机底噪（100 Hz 嗡鸣）。

#### 4. 工业化学电解槽（`IR_Placeable_ChemicalElectrolyzer`）
- **需要音效**：`start`（直流整流器上电吸合）、`loop_electrolysis`（直流电解与密集微气泡析出）、`stop`（断电泄放）。
- **物理机制与参考文献**：高功率直流整流变压器嗡鸣（100/200/300 Hz）+ 阴极析氢/阳极析氧微气泡毯持续析出破裂 [R6][R11][R12]。
- **核心频谱特征**：
  - 直流整流嗡鸣：干净、稳定的 100 Hz + 200 Hz + 300 Hz 电磁铁芯磁致伸缩声（无电弧炉的狂暴噼啪），体现“大电流直流精密化学工业”质感。
  - 微气泡高频嘶嘶层（Fizz）：电解微气泡半径极小（0.1–1 mm）[R12]，按 Minnaert 公式共振与液面破裂能量集中在 **3–12 kHz**，表现为致密、细腻、微沸的碳酸/电解嘶嘶声，穿插少量 1–3 kHz 合并大气泡咕嘟声。
- **DSP 合成策略**：平稳谐波嗡鸣层 + 高密度微小颗粒噪声经 3.5–11 kHz 带通与快速随机包络调制，辅以低频度（3–6 次/秒）单气泡 Minnaert 阻尼正弦上扫脉冲。

---

### 3.3 能源与电力系统（5 个功能建筑 + 2 个基建配件）

#### 5. 工业原型电机（`IR_Placeable_PrototypeGenerator`）
- **需要音效**：`start`（起动拉升）、`loop`（稳态发电，支持 1x/2x/3x 挡位音高与响度联动）、`stop`（熄火停机）、`refuel`（加注生物燃料/木板）、`trip`（过载跳闸脱扣）。
- **物理机制与参考文献**：小型燃料原动机往复燃烧排气脉冲 + 交流发电机电磁/机械噪声 [R5]。
- **核心频谱特征**：
  - 点火基频与低阶谐波：按 $f_{\text{fire}} = \frac{n \cdot z}{120}$ [R5]，以单缸/双缸四冲程原型机（约 1500–1800 RPM）为蓝本，点火基频落在 **25–60 Hz**，主能量集中在 **63–250 Hz** 倍频程（排气突突脉冲）及 250–1500 Hz 缸体/飞轮机械噪声。
  - 4 kHz 以下由排气与机械主导 [R5]，高频仅保留适度冷却风扇与气门室清脆机械声（1.5–4 kHz），避免刺耳。
- **DSP 合成策略**：非对称脉冲波/宽脉冲列驱动低通谐振腔（模拟排气管共振）+ 同步调制曲轴机械噪声，确保循环时长精确包含整数个点火周期。

#### 6. 储电模块（`IR_Placeable_BatteryBank`）
- **需要音效**：`mode_switch`（自动/仅充/仅放模式切换）、`loop_active`（大电流充放电时的极轻微逆变器底噪，可选低音量）。
- **物理机制与参考文献**：双向 DC-AC 逆变器磁致伸缩与开关边带 [R6] + 内部接触器切换 [R3]。
- **核心频谱特征**：
  - 稳态声应非常克制（近距离 2–3 m 内才隐约可闻）：100 Hz 极低电平磁致伸缩嗡鸣 + 极轻微 5–8 kHz 窄带逆变器电子底噪 [R6]。
  - 切模式：复用紧凑型继电器吸合声（干脆、无拖尾）[R3]。

#### 7. 电容模块（`IR_Placeable_CapacitorBank`）
- **需要音效**：`mode_switch`（切模式）、`charge_whine`（高功率快充/快放动态啸叫，随功率占比调节音量/音高）。
- **物理机制与参考文献**：高电压大容量电容器电致伸缩（Electrostriction）+ 强电流母排洛伦兹力振动 [R6]。
- **核心频谱特征**：
  - 与储电模块区分：电容模块承担 720W 快充 / 1200W 削峰快放，声学上具备标志性的**高频充能上扫/脉冲电致伸缩啸叫**（主峰 2.5–6 kHz 窄带微弱双音，随充放电电流幅值正相关 [R6]）+ 100/200 Hz 强电流母排低嗡。

#### 8. 工具充电站（`IR_Placeable_ToolChargingStation`）
- **需要音效**：`dock`（放入电动工具磁吸落位）、`undock`（拔出工具）、`loop_charging`（磁感应充电线圈啸叫）、`charge_complete`（充满提示音）。
- **物理机制与参考文献**：磁感应线圈安培力振动（Coil Whine，$F_p \propto B^2$）[R7]。
- **核心频谱特征**：
  - 充电 Loop：近场轻柔的 100/120 Hz 磁耦合微嗡 + 2.8–4.5 kHz 极细微平稳线圈啸叫 [R7]（人耳敏感区，响度必须压低避免烦躁）。
  - 磁吸落位：金属-橡胶底座闷响（180–600 Hz）+ 轻微磁铁“咔嗒”吸合（1.8–4 kHz，衰减 <4 ms）。
  - 充满提示：双音短促压电蜂鸣（与雷达终端 `piezo_beep` 统一风格，例如 1800 Hz → 2400 Hz，无混响尾音）。

#### 9. 电灯（`IR_Placeable_IndustrialLamp`）
- **需要音效**：`toggle_on` / `toggle_off`（老式航海搪瓷立灯机械开关）、`hum`（极微弱镇流器嗡鸣，可选仅贴近灯罩时可闻）。
- **物理机制与参考文献**：铁芯电感镇流器 2 倍工频磁致伸缩（100/120 Hz）[R1][R6] + 机械拨动/拉线开关瞬态 [R3]。
- **核心频谱特征**：
  - 开关：干脆单发双脉冲（0 ms 金属拨片起跳 + 6 ms 弹簧到位锁止，1–5 kHz 宽带瞬态，总长 <40 ms）。
  - 镇流器底噪（可选）：100 Hz 基频 + 200/300 Hz 极低电平谐波，衰减半径极小（<2.5 m）。

#### 10–11. 电缆（`IR_Placeable_PowerCable`）与电缆连接头（`IR_CableConnector`）
- **定位**：被动电网基建，**不需要常驻 Loop**（避免满船铺满电缆时造成声道拥堵与听觉疲劳）。
- **需要音效（轻量级交互瞬态）**：
  - 电缆合闸复位：复用共享断路器合闸音效 [R3]。
  - 连接头拉线/插拔：短促绝缘套插接闷响（200–800 Hz）+ 金属卡扣轻响（2–5 kHz，衰减 <3 ms），拉线接通时可加 5 ms 极轻电火花瞬态（4–10 kHz）。

---

### 3.4 自动化物流系统（3 个）

#### 12. 传送带（`IR_Placeable_ConveyorBelt`）
- **需要音效**：`loop_run`（平稳运行，支持 1x/2x 速度联动）、`toggle`（启停微开关）、`item_place` / `item_take`（放取物品轻响）。
- **物理机制与参考文献**：驱动电机与减速机 + 托辊轴承滚动 + 橡胶皮带与滚筒摩擦 [R13]。
- **核心频谱特征**（直接采用 [R13] 声学相机实测频段）：
  - 驱动与机械啮合：22–1000 Hz 宽带低中频滚筒底噪（主峰集中在 ~300–850 Hz）。
  - 托辊轴承滚动纹理：1.4–1.8 kHz 柔和带通周期滚动噪声（实测 1570–1581 Hz），叠加以托辊通过频率（3–8 Hz）调制的轻微节律。
  - 皮带表面微摩擦：2.2–3.0 kHz 极低电平沙沙声（实测 2508–2544 Hz），过滤掉刺耳的 8 kHz 电机啸叫以保证全船多条传送带叠加时不吵闹。

#### 13. 智能分拣分流器（`IR_Placeable_ConveyorSplitter`）
- **需要音效**：`divert_actuate`（分拣挡板切换瞬态）、`filter_set` / `filter_clear`（设置/清除筛选提示）、`loop_run`（轻型分拣内部滚轮底噪）。
- **物理机制与参考文献**：电磁螺线管/气动摆臂撞击限位块 [R3][R4]。
- **核心频谱特征**：
  - 分拣拨叉动作：干脆的 20–35 ms 机械拨动声（250–900 Hz 塑料/轻金属导板撞击 + 1.5–4 kHz 电磁阀吸合轻响），音色比断路器更轻快、清脆。

#### 14. 工业漏斗（`IR_Placeable_StorageHopper`）
- **需要音效**：`transfer_clunk`（物品装卸吞吐瞬态）、`filter_set` / `filter_clear`（筛选提示）。
- **物理机制与参考文献**：金属溜槽/活门开合与物品落入箱体的阻尼碰撞 [R1][R2]。
- **核心频谱特征**：
  - 装卸吞吐：低中频金属活门轻扣（180–650 Hz，衰减 8–12 ms）+ 短促阻尼落物闷响（无高频尖啸，避免高频吞吐时造成听觉疲劳）。

---

### 3.5 探测、农业与生活设备（3 个）

#### 15. 相控阵雷达（`IR_Placeable_PhasedArrayRadar`）
- **注意物理结构**：本建筑为**四面固定式有源相控阵雷达塔**，无机械旋转天线，因此**不应**做成老式机械旋转雷达的齿轮声。
- **需要音效**：`power_on`（上电自检 + 散热风机起转）、`loop_active`（液冷/风冷散热风机 + T/R 阵面电源脉冲底噪）、`power_off`（风机惰转停机）。
- **物理机制与参考文献**：军用电子舱轴流散热风机（BPF 离散单音 + 宽带湍流）[R15] + 固态发射机脉冲重复频率（PRF）电磁微嗡 [R6]。
- **核心频谱特征**：
  - 散热风机：宽带空气湍流（300–3500 Hz 粉/带通噪声）+ 柔和的叶片通过频率单音（如 7 叶 × 2400 RPM → BPF ≈ 280 Hz 及 560 Hz 二次谐波，音量克制）[R15]。
  - 雷达阵面电子感：叠加极微弱、规律的脉冲调制高频丝丝声（PRF 约 12–20 Hz 轻度调制 2–5 kHz 窄带底噪），营造军用四面盾“静默但蕴含大功率”的氛围。

#### 16. 小型洒水器（`IR_Placeable_SmallSprinkler`）
- **需要音效**：`spray_loop`（喷洒水流循环）、`toggle_on` / `toggle_off`（电磁水阀开闭）、`pour_water`（加水）。
- **物理机制与参考文献**：加压水射流喷口湍流 + 自激振荡水压脉冲 + 细密水滴撞击叶面/甲板 [R1][R11][R16]。
- **核心频谱特征**：
  - 喷口射流嘶嘶声：宽带带通白/粉噪（1.2–9 kHz，中心 2.5–5 kHz），配合 1–2.5 kHz 轻微自激水压波动 [R16]。
  - 水滴落点层：高密度微随机短脉冲（2–7 kHz，持续 1–3 ms），呈现湿润清脆的“沙沙”洒水感，并叠加微弱的 120–300 Hz 小型加压水泵底噪。

#### 17. 电磁炉（`IR_InductionCooker`）
- **需要音效**：`install` / `uninstall`（嵌入/拆下烹饪锅底座）、`loop_heating`（通电加热：铁磁锅底电磁嗡鸣 + 内部散热风扇 + 间歇功率调节滴答）。
- **物理机制与参考文献**：23–45 kHz 超声波逆变受 50/60 Hz 工频包络调制产生 100/120 Hz 倍频电磁激振力 [R14] + 锅底铁磁振动 + 小型轴流散热风扇 [R15]。
- **核心频谱特征**（直接采用 [R14] 实测结果）：
  - 电磁锅底嗡鸣：清晰的 **100/120 Hz 及其倍频（200/240 Hz, 300/360 Hz）** 柔和蜂鸣，外加极轻微 2.5–4 kHz 锅底高频磁致微颤。
  - 内部小风扇：柔和的 400–2500 Hz 宽带风噪，与原版烹饪锅沸腾声共存而不冲突（注意代码已调用 `emitter.Stop()` 关闭原版柴火燃烧声，电磁炉声正好无缝替代柴火声）。
  - 功率调节继电器：每 2–4 秒可点缀一次极轻的内部继电器短促微响（可做在 Loop 中或独立随机触发）。

---

## 4. 分批实现优先级与验收标准

1. **Batch 1（最高优先 · 核心工业产线与原动机）**：共享面板开关/断路器库 + 工业原型电机 + 4 台矿石加工机（粉碎机、电弧炉含炸炉、洗矿机、电解槽）。
2. **Batch 2（高优先 · 生活/农业与雷达）**：电磁炉、小型洒水器、相控阵雷达塔、工具充电站。
3. **Batch 3（中优先 · 储能与照明）**：储电模块、电容模块、电灯、电缆/连接头交互瞬态。
4. **Batch 4（中低优先 · 物流自动化）**：传送带、智能分拣分流器、工业漏斗（需重点控制多实例并发响度与 3D 衰减距离，防止工业区听觉轰炸）。

**每批生成后必须执行**：
- 自动输出对应频谱图（`*_spectral_analysis.png`）与 HTML 试听页（`*_audition.html`），逐一核验无直流偏移、无高 Q 陶瓷碗振铃、循环首尾无缝、尾部硬置零无底噪拖尾。
