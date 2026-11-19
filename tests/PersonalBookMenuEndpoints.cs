using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public partial class AmmonomiconController
{
    public static bool HasInstance { get { return Instance != null; } }
    public static AmmonomiconController ForceInstance { get { return Instance; } }
    public bool HandlingQueuedUnlocks;
    private bool m_transitionIsQueued;
    private AmmonomiconPageRenderer m_ImpendingLeftPageManager, m_ImpendingRightPageManager;
    public AmmonomiconPageRenderer CurrentLeftPageRenderer, CurrentRightPageRenderer;
    public AmmonomiconPageRenderer ImpendingLeftPageRenderer { get { return m_ImpendingLeftPageManager; } }
    public AmmonomiconPageRenderer ImpendingRightPageRenderer { get { return m_ImpendingRightPageManager; } }
    public AmmonomiconInstanceManager Ammonomicon = new AmmonomiconInstanceManager();
    private void ForceTerminateClosing() { m_isClosing = false; }
    private IEnumerator HandleQueuedUnlocks_CR(List<object> entries)
    {
        HandlingQueuedUnlocks = true;
        foreach (object entry in entries)
        {
            Object.Instantiate((Object)new GameObject(), new Vector3(), Quaternion.identity);
            yield return null;
        }
        HandlingQueuedUnlocks = false;
    }
}
public class AmmonomiconInstanceManager : MonoBehaviour { }
public class AmmonomiconPageRenderer : MonoBehaviour
{
    public enum PageType { EQUIPMENT_LEFT, EQUIPMENT_RIGHT, DEATH_LEFT, DEATH_RIGHT }
    public PageType pageType;
    public Renderer targetRenderer = new Renderer();
}
