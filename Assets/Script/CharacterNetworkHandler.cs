using Fusion;
using UnityEngine;
using Invector.vCharacterController;


public class CharacterNetworkHandler : NetworkBehaviour
{
    private vThirdPersonController controller;
    private vThirdPersonInput input;


    private void Awake()
    {
        controller = GetComponent<vThirdPersonController>();
        input = GetComponent<vThirdPersonInput>();
    }


    public override void Spawned()
    {
        if (controller == null) controller = GetComponent<vThirdPersonController>();
        if (input == null) input = GetComponent<vThirdPersonInput>();


        // Nếu không phải nhân vật của mình (Remote Player), tắt script input đi để không nhận phím bấm nhầm
        if (!Object.HasInputAuthority)
        {
            if (input != null) input.enabled = false;
            // Quan trọng: Tắt Character Controller của người khác trên máy mình để Network Transform tự lo việc đồng bộ vị trí
            if (controller != null) controller.enabled = false; 
        }
    }


    public override void FixedUpdateNetwork()
    {
        // Chỉ xử lý logic cho Local Player sở hữu object này
        if (Object.HasInputAuthority && input != null && controller != null)
        {
            // Invector tự xử lý input và di chuyển mượt mà ở máy local, 
            // Network Transform sẽ tự động đồng bộ vị trí đi các máy khác mà không cần dùng RPC gây giật lag.
        }
    }
}
