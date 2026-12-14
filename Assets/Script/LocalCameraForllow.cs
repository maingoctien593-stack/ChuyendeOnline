using UnityEngine;
using Unity.Cinemachine; // Namespace chuẩn của Cinemachine 3
using Fusion;


public class LocalCameraFollow : MonoBehaviour
{
    private CinemachineCamera _cinemachineCamera;


    private void Awake()
    {
        _cinemachineCamera = GetComponent<CinemachineCamera>();
    }


    /// <summary>
    /// Hàm này được gọi từ PlayerSpawner hoặc Player script khi player cục bộ xuất hiện
    /// </summary>
    public void SetTarget(Transform targetTransform)
    {
        if (_cinemachineCamera != null)
        {
            // Trong Cinemachine 3, gán trực tiếp Transform vào Follow và LookAt
            _cinemachineCamera.Follow = targetTransform;
            _cinemachineCamera.LookAt = targetTransform;
        }
    }
}
