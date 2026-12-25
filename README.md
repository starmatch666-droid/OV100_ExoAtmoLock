# OV100_ExoAtmoLock

KSP 1.12.5 轻量零依赖插件，**仅挂载于 SOCK `OV-100` 驾驶舱（`benjee10_shuttle_forwardFuselage`）**，在大气层外自动锁定机翼控制面与熄火后的 RS-25 主发动机矢量，再入大气层时仅恢复机翼控制面。

## 功能特点
- **严格限定 OV-100 座舱**：通过 `ModuleManager` 仅向 `benjee10_shuttle_forwardFuselage` 注入模块，不影响其他飞船。
- **机翼控制面（`ModuleControlSurface`，含 AtmosphereAutopilot 兼容）**：
  - **上升段自动锁舵面**（默认开启，PAW 可切换）：只要 RS-25 主发动机正在燃烧，自动锁定全部气动舵面（纯矢量控姿，避免高马赫下垂尾/副翼与 RS-25 抢控）；熄火 `1.5s` 后自动恢复。
  - 进入大气层外时自动备份每个舵面原有的 Pitch/Yaw/Roll 激活状态并全部锁定（仅首次从未锁定→锁定时备份，不会因上升段→大气外过渡而覆盖原掩码）。
  - 再入大气层时按 `500 m` / 气压迟滞精准恢复原状态。
- **RS-25 主发动机矢量（绝不碰 AJ-10 OMS）**：
  - 大气层外爬升段（如 85 → 110 km MECO 前）只要 RS-25 仍在燃烧就不会误锁。
  - 熄火持续 `1.5s` 后自动锁定全部 RS-25 矢量（`gimbalLock = true`）。
  - **再入大气层时保持 RS-25 锁定不自动恢复**（PAW 面板额外提供 `手动解锁 RS-25 矢量` 应急按钮）。
- **机械臂一键锁死/解锁按钮**（VAB/SPH 与飞行中均可点）：
  - 在 `OV-100 前机身` 右键面板直接显示 `机械臂：已锁死 [点击解锁]` / `机械臂：已解锁 [点击锁死]`，一键同步切换**全部关节锁止** + **末端 `LEE` 的 `Root` 自动加固**（也可在动作组绑定 `一键切换机械臂锁止`）。
- **完整存档持久化**：锁定状态与原舵面掩码均写入存档，在轨读档不丢状态。

## 依赖
- ModuleManager（仅用于向 `benjee10_shuttle_forwardFuselage` 注入模块）
- 无 Harmony 或其他第三方 DLL 依赖

## 安装
将 `GameData/OV100_ExoAtmoLock` 复制到 KSP 安装目录的 `GameData/` 下即可。

## 许可证
[STARM Noncommercial License 1.0](LICENSE)（仅覆盖本仓库原创代码与配置）。
