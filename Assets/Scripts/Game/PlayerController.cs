using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts
{
    // 내 몸의 이동과 카메라(DP FirstPersonController의 자리). 네트워크를 확인하려고 만든 임시 조작이다. 속도·키·카메라 값은 AI가 정한 임시값이다.
    // WASD 이동, Space 점프, 마우스 시점, 왼쪽 Shift로 1인칭 ↔ 3인칭(햄스터 허브 P-03. 키는 DP와 같게 두었고 햄스터 허브 Q-10에서 정한다).
    // 화면을 클릭하면 마우스가 잠기고 Esc로 풀린다. 마우스가 풀려 있으면 시점과 이동 입력을 받지 않는다(중력은 계속).
    // 이동은 클라이언트 권한이다(DP D-36): 이 위치를 틱마다 판에 보낸다. 다른 사람은 PlayersView가 그린다.
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        public Transform CameraPivot;
        public Renderer Body;                 // 내 몸. 1인칭에서는 숨긴다
        public float RunSpeed = 6f;           // GameSim.RunSpeed(위치 검사)와 맞춘다
        public float JumpSpeed = 5f;
        public float Gravity = 20f;
        public float EyeHeight = 0.5f;        // 햄스터 눈높이(m)
        [Tooltip("마우스 1픽셀당 회전 각도(도)")]
        public float MouseSensitivity = 0.08f;
        [Tooltip("3인칭 카메라: 눈에서 뒤로, 위로(m)")]
        public float ThirdBack = 3f, ThirdUp = 1f;

        public bool ThirdPerson = true;
        public bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;
        public float YawDeg => _yaw;
        public float PitchDeg => _pitch;

        private CharacterController _body;
        private float _yaw, _pitch, _verticalSpeed;

        private void Awake()
        {
            _body = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
        }

        private void OnDisable()
        {
            SetCursorLock(false);
        }

        // 판이 정한 자리로 옮긴다(출발 자리, 다시 받은 판).
        public void Teleport(Vector3 position, float yawDeg)
        {
            if (_body == null) _body = GetComponent<CharacterController>();
            _body.enabled = false;
            transform.position = position;
            _body.enabled = true;
            _yaw = yawDeg;
            _verticalSpeed = 0f;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) SetCursorLock(false);
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && !CursorLocked && GUIUtility.hotControl == 0 && !OverMenu(mouse.position.ReadValue())) SetCursorLock(true);

            var move = Vector3.zero;
            bool jump = false;
            if (CursorLocked && keyboard != null && mouse != null)
            {
                var look = mouse.delta.ReadValue();
                _yaw += look.x * MouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - look.y * MouseSensitivity, -85f, 85f);
                float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                float z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
                move = Vector3.ClampMagnitude(new Vector3(x, 0f, z), 1f);
                jump = keyboard.spaceKey.wasPressedThisFrame;
                if (keyboard.leftShiftKey.wasPressedThisFrame) ThirdPerson = !ThirdPerson;
            }
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);

            if (_body.isGrounded)
            {
                _verticalSpeed = -1f;
                if (jump) _verticalSpeed = JumpSpeed;
            }
            else _verticalSpeed -= Gravity * Time.deltaTime;
            var velocity = transform.TransformDirection(move) * RunSpeed;
            velocity.y = _verticalSpeed;
            _body.Move(velocity * Time.deltaTime);

            UpdateCamera();
        }

        // 임시 메뉴(TempMenuView)는 화면 왼쪽 위에 있다. 그 위를 클릭하면 마우스를 잠그지 않는다.
        private bool OverMenu(Vector2 screen) => screen.x < TempMenuView.Width + 20f && Screen.height - screen.y < TempMenuView.Height + 20f;

        private void UpdateCamera()
        {
            if (Body != null) Body.enabled = ThirdPerson;
            if (CameraPivot == null) return;
            var eye = transform.position + Vector3.up * EyeHeight;
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            CameraPivot.rotation = rotation;
            CameraPivot.position = ThirdPerson ? eye + rotation * new Vector3(0f, ThirdUp, -ThirdBack) : eye;
        }

        private void SetCursorLock(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
