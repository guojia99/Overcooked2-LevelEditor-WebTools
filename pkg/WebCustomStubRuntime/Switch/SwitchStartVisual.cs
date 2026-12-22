using System.Collections;
using UnityEngine;
using LevelEditorStub;

namespace CustomStub
{
    /// <summary>
    /// 初始关闭开关的开局外观、专用按钮的机器输出指示。
    ///
    /// 背景：宿主 PseudoPrefabSwitch.Setup 无条件把按钮 bit 设为 activeMaterial
    /// （绿），关闭色的切换者是同步期才挂载的 ClientSwitchCosmeticDecisions
    /// （轮询 Interactable.enabled）——开局（intro 运镜期）有一段绿色闪烁，真机
    /// 侧更无任何保障；互锁对的初始按下侧因此表现为「开局全绿」（2026-09-28
    /// 用户实测报告）。
    ///
    /// 职责（挂在开关伪根上，与 SwitchReenable 同位）：
    ///  - 读同物体 PseudoPrefabSwitchStub.startEnabled（LevelEditorStub 随包分发，
    ///    asmdef 直引，无需反射）；普通开关仅处理初始关闭。
    ///  - 等 child 就绪（扫子树 SwitchCosmeticDecisions，SwitchReenable 同款
    ///    轮询等待模式，最多 20s——真机 child 由关卡加载器在 sceneLoaded 之后
    ///    实例化）后：
    ///      ① m_buttonBit.sharedMaterial = m_inactiveMaterial（开局即关闭色）；
    ///      ② 预置 TriggerDisableScript.m_script.enabled = false（同步握手前就
    ///        不可按；ClientTriggerDisableScript 之后按 m_startEnabled 再写同值，
    ///        无冲突；后续 relay 的 Disable/Reset 走消息通道照常工作）。
    ///  - Renderer/Behaviour 均为 UnityEngine 类型，取到引用后直改；两个材质
    ///    字段经一次性反射缓存（SwitchCosmeticDecisions 在 Assembly-CSharp，
    ///    asmdef 编译期不可见）。
    ///
    /// 通道：编辑器写回烘焙组件（编辑器 Play 直用，StubIO.ApplySwitch 增删）；
    /// 真机场景烘焙件是 Missing Script 死件，由 EntryPoint.HealSwitchStartVisuals
    /// 扫描 PseudoPrefabSwitchStub 补挂——无 tag 载体，stub 组件本身就是权威数据。
    /// </summary>
    public class SwitchStartVisual : MonoBehaviour
    {
        private static System.Reflection.FieldInfo s_buttonBitField;
        private static System.Reflection.FieldInfo s_inactiveField;
        private static bool s_fieldsResolved;

        private Component m_source;
        private System.Reflection.FieldInfo m_output;
        private Object m_lastOutput;
        private Behaviour m_interactable;
        private Renderer m_bit;
        private Material[] m_materials;
        private ParticleSystem[] m_glows;
        private GameObject m_linkTarget;
        private Coroutine m_bindRoutine;
        private bool m_sodaButton;
        private int m_colour = -1;

        internal static bool IsMachineButton(PseudoPrefabSwitchStub stub)
        {
            if (stub == null || stub.pseudoPrefabSO == null) return false;
            string id = stub.pseudoPrefabSO.prefabName;
            return id == "p_dlc08_button_condiments" || id == "p_dlc08_button_drinks";
        }

        private IEnumerator Start()
        {
            var stub = GetComponent<PseudoPrefabSwitchStub>();
            TryBindMachine();
            if (stub == null || stub.startEnabled) yield break;

            float waited = 0f;
            Component cos = null;
            while (true)
            {
                cos = FindCosmetic();
                if (cos != null)
                    break;
                waited += Time.unscaledDeltaTime;
                if (waited > 20f)
                {
                    StubLog.LogWarn("[SwitchStartVisual] 等待按钮 child 超时（20s），关闭外观未应用: " + name);
                    yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }

            ApplyMaterial(cos);
            DisableInteractable();
            StubLog.Log("[SwitchStartVisual] " + name +
                " 初始关闭：已应用关闭材质并预禁用交互（开局即关闭色）");
        }

        private void TryBindMachine()
        {
            var stub = GetComponent<PseudoPrefabSwitchStub>();
            if (!IsMachineButton(stub)) return;
            GameObject target = stub.objectToTrigger != null && stub.objectToTrigger.Length == 1
                ? stub.objectToTrigger[0] : null;
            if (target == m_linkTarget) return;

            if (m_bindRoutine != null)
            {
                StopCoroutine(m_bindRoutine);
                m_bindRoutine = null;
            }
            m_linkTarget = target;
            m_source = null;
            m_output = null;
            m_lastOutput = null;
            m_interactable = null;
            m_bit = null;
            m_materials = null;
            m_glows = null;
            m_sodaButton = false;
            m_colour = -1;
            if (target != null)
                m_bindRoutine = StartCoroutine(BindMachine(target));
        }

        // 原版颜色循环按按压次数前进。DLC11 汽水机只有橙味汽水和沙士，
        // 因此把按钮调色板与网络循环一起缩为两项，避免多出绿色第三档。
        private IEnumerator BindMachine(GameObject target)
        {
            if (target == null) yield break;
            var machine = target.GetComponent<PseudoPrefabStub>();
            if (machine == null || machine.pseudoPrefabSO == null) yield break;
            string id = machine.pseudoPrefabSO.prefabName;
            // DLC11 汽水机也通过 PickupItemSwitcher 更新 PickupItemSpawner，
            // 不能按 IngredientPropertiesComponent（酱料机的输出组件）读取。
            bool pickup = id == "dlc08_drink_machine" || id == "dlc11_drink_dispenser";
            if (!pickup && id != "dlc08_condiment_dispenser" && id != "dlc11_condiment_dispenser") yield break;
            m_sodaButton = id == "dlc11_drink_dispenser";
            var sourceType = pickup ? GameApi.PickupItemSpawnerType : GameApi.IngredientPropertiesType;
            m_output = pickup ? GameApi.PickupItemPrefabField : GameApi.Field(sourceType, "m_ingredientOrderNode");
            var cycleType = GameApi.Find("TriggerColourCycle");
            var renderer = GameApi.Field(cycleType, "m_renderer");
            var materials = GameApi.Field(cycleType, "m_materials");
            var glows = GameApi.Field(cycleType, "m_glowEffects");
            if (m_output == null || renderer == null || materials == null) yield break;
            for (int attempt = 0; attempt < 80 && target != null; attempt++)
            {
                var cycles = GetComponentsInChildren(cycleType, true);
                var sources = target.GetComponentsInChildren(sourceType, true);
                if (cycles.Length != 0 && sources.Length != 0)
                {
                    var cycle = cycles[0];
                    m_bit = renderer.GetValue(cycle) as Renderer;
                    m_materials = materials.GetValue(cycle) as Material[];
                    if (glows != null) m_glows = glows.GetValue(cycle) as ParticleSystem[];
                    if (m_sodaButton && m_materials != null && m_materials.Length >= 3)
                    {
                        // 原版饮料档位依次为绿、红、橙。DLC11 只使用红/橙，
                        // 重排后索引 0=橙味汽水、索引 1=沙士。
                        m_materials = new Material[] { m_materials[2], m_materials[1] };
                        materials.SetValue(cycle, m_materials);
                        if (glows != null && m_glows != null && m_glows.Length >= 3)
                        {
                            m_glows = new ParticleSystem[] { m_glows[2], m_glows[1] };
                            glows.SetValue(cycle, m_glows);
                        }
                    }
                    if (GameApi.TriggerDisableType != null && GameApi.DisableScriptField != null)
                    {
                        var disable = GameApi.GetComponent(cycle.gameObject, GameApi.TriggerDisableType);
                        if (disable != null) m_interactable = GameApi.DisableScriptField.GetValue(disable) as Behaviour;
                    }
                    m_source = sources[0];
                    if (m_sodaButton) SetMachineButtonColour(0);
                    yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }
        }

        private void LateUpdate()
        {
            // Web 写回可能在 Start 之后才填入 objectToTrigger。每帧检查引用是否
            // 已出现/改变，避免专用按钮一直停留在默认绿色。
            TryBindMachine();
            if (m_source == null || m_bit == null || m_materials == null || m_output == null ||
                (m_interactable != null && !m_interactable.enabled)) return;
            var output = m_output.GetValue(m_source) as Object;
            if (output == null) return;
            if (output != m_lastOutput)
            {
                m_lastOutput = output;
                string id = output.name.ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
                if (m_sodaButton)
                {
                    // DLC11 的唯一两种输出：橙味汽水为橙，沙士为红。
                    // 未识别到名称时留在橙档，不能退回伪按钮默认的绿色材质。
                    if (id.Contains("rootbeer")) m_colour = 1;
                    else m_colour = 0;
                }
                else
                {
                    // 酱料：黄、红；原版饮料：绿、红、橙。
                    if (id.Contains("mustard") || id.Contains("drink01")) m_colour = 0;
                    else if (id.Contains("ketchup") || id.Contains("drink02")) m_colour = 1;
                    else if (id.Contains("drink03") || id.Contains("orangesoda")) m_colour = 2;
                    else m_colour = -1;
                }
            }
            SetMachineButtonColour(m_colour);
        }

        private void SetMachineButtonColour(int colour)
        {
            if (colour < 0 || m_materials == null || colour >= m_materials.Length || m_bit == null) return;
            m_colour = colour;
            if (m_bit.sharedMaterial != m_materials[colour]) m_bit.sharedMaterial = m_materials[colour];
            if (m_glows == null) return;
            for (int i = 0; i < m_glows.Length; i++)
                if (m_glows[i] != null && m_glows[i].gameObject.activeSelf != (i == colour))
                    m_glows[i].gameObject.SetActive(i == colour);
        }

        /// <summary>子树找 SwitchCosmeticDecisions（Assembly-CSharp 全局类型，
        /// 按简单名匹配——ButtonLogicRelay 解析 PseudoPrefab 同款模式）。</summary>
        private Component FindCosmetic()
        {
            var found = GetComponentsInChildren<Component>(true);
            for (int i = 0; i < found.Length; i++)
            {
                var c = found[i];
                if (c != null && c.GetType().Name == "SwitchCosmeticDecisions")
                    return c;
            }
            return null;
        }

        private void ApplyMaterial(Component cos)
        {
            ResolveFields();
            var bit = s_buttonBitField != null ? s_buttonBitField.GetValue(cos) as Renderer : null;
            var mat = s_inactiveField != null ? s_inactiveField.GetValue(cos) as Material : null;
            if (bit == null || mat == null)
            {
                StubLog.LogWarn("[SwitchStartVisual] " + name +
                    " 缺少 buttonBit/inactiveMaterial 引用，关闭材质未应用");
                return;
            }
            bit.sharedMaterial = mat;
        }

        /// <summary>预禁用交互：TriggerDisableScript.m_script（通常 Interactable）。
        /// GameApi 已缓存该类型/字段（SwitchReenable 同款）。</summary>
        private void DisableInteractable()
        {
            if (GameApi.TriggerDisableType == null)
                return;
            var found = GetComponentsInChildren(GameApi.TriggerDisableType, true);
            if (found.Length == 0 || GameApi.DisableScriptField == null)
                return;
            var behaviour = found[0] != null
                ? GameApi.DisableScriptField.GetValue(found[0]) as Behaviour
                : null;
            if (behaviour != null)
                behaviour.enabled = false;
        }

        private static void ResolveFields()
        {
            if (s_fieldsResolved) return;
            s_fieldsResolved = true;
            try
            {
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm == null) continue;
                    var t = asm.GetType("SwitchCosmeticDecisions", false);
                    if (t == null) continue;
                    s_buttonBitField = t.GetField("m_buttonBit");
                    s_inactiveField = t.GetField("m_inactiveMaterial");
                    break;
                }
            }
            catch (System.Exception ex)
            {
                StubLog.LogWarn("[SwitchStartVisual] 反射解析 SwitchCosmeticDecisions 失败: " + ex.Message);
            }
        }
    }
}
