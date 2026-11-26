using UnityEngine;
using UnityEditor;
using System.Text;
using System.IO;

/// <summary>
/// Diagnostic: compares the WheelCollider of every wheel with the visual wheel
/// (rendered mesh bounds) and with the ground plane.
/// Run from the menu: Tools/WRX/Wheel Report.
/// </summary>
public static class WRXWheelReport
{
    const string LogFile = "Logs/WRXWheelReport.log";

    // Отчёт запускается только вручную: Tools/WRX/Wheel Report.
    // Автозапуск при каждой компиляции убран - ничего в редакторе не должно
    // запускаться само.
    [MenuItem("Tools/WRX/Wheel Report")]
    public static void Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== WRX wheel report ===");
        var car = GameObject.Find("WRX_Car2014");
        if (car == null) { sb.AppendLine("car not found in scene"); Finish(sb); return; }

        sb.AppendLine("car world pos: " + car.transform.position.ToString("F4"));
        var rb = car.GetComponent<Rigidbody>();
        if (rb != null)
        {
            sb.AppendLine("rigidbody: mass=" + rb.mass + " com(local)=" + rb.centerOfMass.ToString("F4")
                          + " com(world)=" + (rb.worldCenterOfMass.ToString("F4"))
                          + " isKinematic=" + rb.isKinematic + " sleep=" + rb.IsSleeping());
        }

        var ground = GameObject.Find("WRX_Ground");
        float groundY = 0f;
        if (ground != null)
        {
            var rend = ground.GetComponentInChildren<MeshRenderer>();
            if (rend != null)
            {
                var b = rend.bounds;
                groundY = b.max.y;
                sb.AppendLine("ground bounds: " + b.ToString("F4") + " (surface y=" + groundY.ToString("F4") + ")");
            }
        }

        foreach (var wc in car.GetComponentsInChildren<WheelCollider>(true))
        {
            var pivot = wc.transform;
            var visual = pivot.Find("Visual");
            sb.AppendLine("--- " + pivot.name + " ---");
            sb.AppendLine("  pivot world: " + pivot.position.ToString("F4"));
            sb.AppendLine("  collider: radius=" + wc.radius.ToString("F4")
                          + " center(local)=" + wc.center.ToString("F4")
                          + " center(world)=" + (wc.transform.TransformPoint(wc.center)).ToString("F4")
                          + " suspensionDistance=" + wc.suspensionDistance
                          + " spring=" + wc.suspensionSpring.spring
                          + " damper=" + wc.suspensionSpring.damper
                          + " targetPos=" + wc.suspensionSpring.targetPosition);
            float bottom = wc.transform.TransformPoint(wc.center).y - wc.radius;
            sb.AppendLine("  collider bottom y=" + bottom.ToString("F4")
                          + "  gap to ground=" + (bottom - groundY).ToString("F4"));

            if (visual == null) { sb.AppendLine("  visual: MISSING"); continue; }
            sb.AppendLine("  visual world: " + visual.position.ToString("F4"));

            foreach (var r in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b = r.bounds;
                sb.AppendLine("  mesh " + r.gameObject.name + " bounds=" + b.ToString("F4")
                              + " size=" + b.size.ToString("F3")
                              + " bottomGap=" + (b.min.y - groundY).ToString("F4")
                              + " centreOffsetFromPivot=" + (b.center - pivot.position).ToString("F4"));
            }
        }

        // steering wheel + dash sanity: any renderer still inside the body?
        var wheelsInst = car.transform.Find("WRX_Wheels");
        sb.AppendLine("WRX_Wheels instance: " + (wheelsInst == null ? "MISSING"
            : "localPos=" + wheelsInst.localPosition.ToString("F4")
              + " localScale=" + wheelsInst.localScale.ToString("F3")
              + " children=" + wheelsInst.childCount));
        sb.AppendLine("--- all renderers named Wheel* ---");
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.gameObject.name.IndexOf("Wheel", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            var b = r.bounds;
            sb.AppendLine("  " + r.gameObject.name + " parent=" + r.transform.parent.name
                          + " worldPos=" + r.transform.position.ToString("F4")
                          + " bounds=" + b.ToString("F4")
                          + " bottomGap=" + (b.min.y - groundY).ToString("F4"));
        }
        sb.AppendLine("--- visual children ---");
        foreach (var v in car.GetComponentsInChildren<Transform>(true))
        {
            if (v.name != "Visual") continue;
            sb.AppendLine("  Visual under " + v.parent.name + " children=" + v.childCount
                          + " renderers=" + v.GetComponentsInChildren<MeshRenderer>(true).Length);
        }
        Finish(sb);
    }

    static void Finish(StringBuilder sb)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
            File.WriteAllText(LogFile, sb.ToString());
        }
        catch (System.Exception) { }
        Debug.Log("[WRXREPORT] written to " + LogFile + "\n" + sb.ToString());
    }
}
