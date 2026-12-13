// SPDX-License-Identifier: Apache-2.0
using UnityEngine;
[DefaultExecutionOrder(10000)]
public sealed class ValidationCapture : MonoBehaviour
{
    private void LateUpdate() => GetComponent<ValidationPlayer>().AfterClothUpdate();
}
