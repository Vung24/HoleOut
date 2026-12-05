using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Popup nạp từ prefab Addressables vào một lớp UI: tạo một lần, các lệnh gọi trước khi nạp xong được xếp hàng chạy sau.
    /// </summary>
    [Serializable]
    internal sealed class AddressablePopup<T> where T : Component
    {
        [SerializeField] AssetReferenceGameObject _prefab;

        T _instance;
        AsyncOperationHandle<GameObject> _handle;
        readonly List<Action<T>> _pending = new();
        Transform _parent;
        Action<T> _onCreated;

        /// <summary>Bản đã tạo; null khi chưa nạp xong.</summary>
        public T Instance => _instance;

        /// <summary>Bắt đầu nạp sẵn; <paramref name="onCreated"/> chạy một lần ngay khi bản popup được tạo.</summary>
        public void Preload(Transform parent, Action<T> onCreated)
        {
            _parent = parent;
            _onCreated = onCreated;
            Load();
        }

        /// <summary>Chạy ngay nếu đã có popup, không thì chờ nạp xong.</summary>
        public void Use(Action<T> action)
        {
            if (_instance) { action(_instance); return; }
            _pending.Add(action);
            Load();
        }

        public void Release()
        {
            _pending.Clear();
            if (_handle.IsValid()) Addressables.ReleaseInstance(_handle);
            _instance = null;
        }

        void Load()
        {
            if (_handle.IsValid() || _prefab == null || !_prefab.RuntimeKeyIsValid()) return;
            _handle = _prefab.InstantiateAsync(_parent, false);
            _handle.Completed += OnLoaded;
        }

        void OnLoaded(AsyncOperationHandle<GameObject> handle)
        {
            if (handle.Status != AsyncOperationStatus.Succeeded || !handle.Result)
            {
                Debug.LogError($"[Popup] Không nạp được popup {typeof(T).Name}: {handle.OperationException}");
                _pending.Clear();
                return;
            }
            _instance = handle.Result.GetComponent<T>();
            _onCreated?.Invoke(_instance);
            var actions = _pending.ToArray();
            _pending.Clear();
            foreach (var action in actions) action(_instance);
        }
    }
}
