using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Asteria.App.ViewModels
{
    /// <summary>Observable collection that can publish large result sets in one UI update.</summary>
    public sealed class BulkObservableCollection<T> : ObservableCollection<T>
    {
        public void AddRange(IEnumerable<T> items)
        {
            CheckReentrancy();
            var changed = false;
            foreach (var item in items)
            {
                Items.Add(item);
                changed = true;
            }

            if (!changed)
                return;

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }

        public void AppendRange(IEnumerable<T> items)
        {
            foreach (var item in items)
                Add(item);
        }

        /// <summary>
        /// Brings the collection in line with <paramref name="target"/> without raising a
        /// destructive Reset. Reordered slots are updated in place with Replace
        /// notifications, so a non-virtualizing ItemsControl keeps its generated item
        /// containers (and their visual trees) and only re-binds their data context.
        /// </summary>
        public void SyncTo(IReadOnlyList<T> target)
        {
            CheckReentrancy();
            var comparer = EqualityComparer<T>.Default;

            while (Count > target.Count)
                RemoveAt(Count - 1);

            var shared = Math.Min(Count, target.Count);
            for (var index = 0; index < shared; index++)
            {
                if (!comparer.Equals(Items[index], target[index]))
                    SetItem(index, target[index]);
            }

            for (var index = shared; index < target.Count; index++)
                Add(target[index]);
        }

        public void ReplaceAll(IEnumerable<T> items)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var item in items)
                Items.Add(item);

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }
}
