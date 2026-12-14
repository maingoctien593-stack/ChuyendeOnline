// using Fusion;
// using UnityEngine;


// public class playerSpawner : SimulationBehaviour, IPlayerJoined
// {
//     public GameObject playerPrefab;


//     // Hàm tự động chạy khi có người chơi kết nối vào phòng
//     public void PlayerJoined(PlayerRef player)
//     {
//         // Chỉ sinh quân cờ cho chính máy cục bộ vừa tham gia
//         if (player == Runner.LocalPlayer)
//         {
//             NetworkObject networkPlayerObject = Runner.Spawn(playerPrefab, new Vector3(0, 1, 0), Quaternion.identity, player);
//             LocalCameraFollow camFollow = FindAnyObjectByType<LocalCameraFollow>();
//             if (camFollow != null)
//             {
//                 camFollow.SetTarget(networkPlayerObject.transform);
//             }

//         }
//     }
// }
using Fusion;
using UnityEngine;


public class PlayerSpawner : SimulationBehaviour, IPlayerJoined
{
    [SerializeField] private GameObject playerPrefab; // Kéo Prefab nhân vật vào đây


    public void PlayerJoined(PlayerRef player)
    {
        // Chỉ cho phép Host/State Authority hoặc tự spawn trong Shared Mode khi đúng player của mình
        if (player == Runner.LocalPlayer)
        {
            if (playerPrefab == null)
            {
                Debug.LogError("Chưa gán Character Prefab vào PlayerSpawner!", this);
                return;
            }


            // Tiến hành spawn nhân vật
            Runner.Spawn(playerPrefab, new Vector3(0, 1, 0), Quaternion.identity, player);
        }
    }
}
