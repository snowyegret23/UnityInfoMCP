using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityInfo.RuntimeFixture
{
    public interface IRuntimeProbe { }
    public class RuntimeProbe : MonoBehaviour, IRuntimeProbe
    {
        public GameObject PublicTarget;
        [SerializeField] private GameObject privateTarget;
        public GameObject[] CollectionTarget;
        public static GameObject StaticTarget;

        public GameObject Trap
        {
            get
            {
                var marker = new GameObject("UIRuntime-GetterWasCalled");
                SceneManager.MoveGameObjectToScene(marker, gameObject.scene);
                throw new InvalidOperationException("Type inspection must not call this getter.");
            }
        }

        public void SetTargets(GameObject target)
        {
            PublicTarget = privateTarget = StaticTarget = target;
            CollectionTarget = new[] { target };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateFixture()
        {
            var scene = SceneManager.CreateScene("UnityInfoRuntimeFixture");
            var active = new GameObject("UIRuntime-Active");
            var inactive = new GameObject("UIRuntime-Inactive");
            var target = new GameObject("UIRuntime-Target");
            foreach (var obj in new[] { active, inactive, target })
                SceneManager.MoveGameObjectToScene(obj, scene);
            active.AddComponent<RuntimeProbe>().SetTargets(target);
            inactive.AddComponent<DerivedRuntimeProbe>();
            inactive.SetActive(false);
        }
    }
}
