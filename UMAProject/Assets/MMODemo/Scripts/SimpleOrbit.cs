using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MMODemo
{
    /// <summary>
    /// 环绕观察某个目标（默认自动找 AvatarPlayground 生成的角色）。
    ///
    /// 操作：
    ///   左键拖拽 → 绕角色旋转
    ///   滚轮     → 拉近/推远
    ///   右键拖拽 → 上下左右平移视点（可选）
    ///
    /// 注意：本工程是 Input System Package (New) only，
    /// 所以用 Mouse.current 而不是 Input.GetAxis。
    /// </summary>
    public class SimpleOrbit : MonoBehaviour
    {
        [Header("目标（留空自动找 AvatarPlayground 的角色）")]
        public Transform target;

        [Header("视角")]
        public Vector3 pivotOffset = new Vector3(0f, 1.05f, 0f);
        public float distance = 3.2f;
        public float minDistance = 0.8f;
        public float maxDistance = 10f;
        public float yaw = 0f;
        public float pitch = 6f;
        public float pitchMin = -40f;
        public float pitchMax = 70f;

        [Header("操作")]
        public float rotateSpeed = 0.28f;   // 度/像素（新版 delta 是像素）
        public float zoomSpeed = 0.02f;     // 距离/滚轮单位
        public bool allowPan = true;
        public bool autoRotate = false;
        public float autoRotateSpeed = 8f;  // 度/秒

        Vector3 panOffset;

        void LateUpdate()
        {
            if (target == null) TryFindTarget();
            if (target == null) return;

            HandleInput();

            if (autoRotate) yaw += autoRotateSpeed * Time.unscaledDeltaTime;

            pitch = Mathf.Clamp(pitch, pitchMin, pitchMax);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            Vector3 pivot = target.position + pivotOffset + panOffset;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            transform.rotation = rot;
            transform.position = pivot - rot * Vector3.forward * distance;
        }

        void HandleInput()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 delta = mouse.delta.ReadValue();

            if (mouse.leftButton.isPressed)
            {
                yaw += delta.x * rotateSpeed;
                pitch -= delta.y * rotateSpeed;
            }
            else if (allowPan && mouse.rightButton.isPressed)
            {
                // 右键平移：按相机朝向在屏幕平面上移动视点
                panOffset += (-transform.right * delta.x + -transform.up * delta.y) * 0.002f * distance;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                distance -= Mathf.Sign(scroll) * zoomSpeed * Mathf.Abs(scroll) * 0.1f;
#else
            if (Input.GetMouseButton(0))
            {
                yaw += Input.GetAxis("Mouse X") * rotateSpeed * 10f;
                pitch -= Input.GetAxis("Mouse Y") * rotateSpeed * 10f;
            }
            else if (allowPan && Input.GetMouseButton(1))
            {
                panOffset += (-transform.right * Input.GetAxis("Mouse X") +
                              -transform.up * Input.GetAxis("Mouse Y")) * 0.1f * distance;
            }
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - scroll * zoomSpeed * 5f, minDistance, maxDistance);
#endif
        }

        void TryFindTarget()
        {
            var pg = FindObjectOfType<AvatarPlayground>();
            if (pg == null) return;

            var dca = pg.GetComponentInChildren<UMA.CharacterSystem.DynamicCharacterAvatar>();
            if (dca != null) target = dca.transform;
        }

        [ContextMenu("对准角色")]
        public void SnapToTarget()
        {
            target = null;
            TryFindTarget();
            if (target != null)
            {
                distance = 3.2f;
                panOffset = Vector3.zero;
                pitch = 6f;
                yaw = 0f;   // 若看到背面，改成 180
            }
        }
    }
}
