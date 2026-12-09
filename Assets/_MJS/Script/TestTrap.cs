using UnityEngine;

namespace MJS
{
    public class TestTrap : Trap
    {
        protected override void OnWarningStart() { Debug.Log("전조 시작"); }
        protected override void OnActivate() { Debug.Log("발동"); }
        protected override void OnFinished() { Debug.Log("종료"); }
    }
}