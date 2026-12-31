using System;
using System.Collections.Generic;

namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Lightweight typed publish/subscribe event bus for decoupled cross-module communication.
    /// </summary>
    public sealed class EventBus
    {
        private readonly Dictionary<Type, List<Delegate>> _subscribers = new Dictionary<Type, List<Delegate>>();

        public void Subscribe<TEvent>(Action<TEvent> handler)
        {
            if (handler == null) return;
            Type type = typeof(TEvent);
            if (!_subscribers.TryGetValue(type, out List<Delegate> list))
            {
                list = new List<Delegate>();
                _subscribers[type] = list;
            }

            if (!list.Contains(handler))
            {
                list.Add(handler);
            }
        }

        public void Unsubscribe<TEvent>(Action<TEvent> handler)
        {
            if (handler == null) return;
            Type type = typeof(TEvent);
            if (_subscribers.TryGetValue(type, out List<Delegate> list))
            {
                list.Remove(handler);
            }
        }

        public void Publish<TEvent>(TEvent evt)
        {
            Type type = typeof(TEvent);
            if (!_subscribers.TryGetValue(type, out List<Delegate> list) || list.Count == 0)
            {
                return;
            }

            // Copy to array so handlers can safely subscribe/unsubscribe during dispatch.
            Delegate[] snapshot = list.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                ((Action<TEvent>)snapshot[i]).Invoke(evt);
            }
        }

        public void Clear()
        {
            _subscribers.Clear();
        }
    }
}
