# 入席等待当前源码核验

`verify-floor840-current-source`独立Opus：最终限定`confirmed`（静态claim/fixture seam），10调查调用/5源码加diff。原因候选身份交接缺证而返回的`unverifiable`记录保留；main补既有交接后解除，没有新增调查或执行。

候选：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，Git `667edf25756ddebd0efd5bc26cc1364108fa8fd2`。main/checker确认审查时HEAD、clean与输入冻结；目前仅docs变化，不能概括为当前整树仍clean。diff由main实际调用export_candidate_diff.py生成，git diff --binary限定src/tests，端点为已接受PR850 `1ba7082ea9766788260602cfddeb6aa73461430f` → 当前候选，保存T/floor840-current.diff。身份为交接来源，非verifier亲跑Git。

- Session:167–220通过原slot/participant门后捕获当时mySlot==0，原wire/binding/recovery/slot/team-entry处理后，仅更新现存waiter的Wire/Slot。不Begin、不续期限、不直接发Ready，Floors/协议未修改。
- Floors:892–925/:1360–1364/:1535–1542保object/host/epoch/generation匹配、原180s/failed门和native阶段由实际加载路径启动的计时，不由Assign重启预算。
- runner:94–105平衡原文切片实际SlotAssign/AcceptWireSession/Descriptor/Wait/Tick/reset；fixture:91–175明确native/input/layout/recovery/transport等边界桩，:205–223完成路径的Ready仅来自productTick。
- Session:137–151的Reject可清mySlot，所以first不是终生首次；当前非零的后来分配不续接。完整MsgReject→再Assign序列未由fixture验证，不扩更强保证或加guard。

未执行命令、未读当前raw，本核不确认compile/test或真实UDP/SDK/hostdispatcher/Unity。执行由另一独立结果核负责。未实机/部署/发行/WINDOW，不代整体正确性；限定源码阻断已解除。
