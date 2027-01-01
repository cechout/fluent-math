using FluentMath.Persistence.Models;

namespace FluentMath.Persistence.Services
{
    // the page state service:
    // holds what the pages keep across a restart in memory and saves every change, debounced
    //
    // - compact sizes: by page type name
    // - display height of the Scientific page, as its display splitter left it
    // - pair of units of each converter: by converter key
    // - extended mode of each converter: by converter key
    public class PageStateService
    {
        // === fields ===

        private PageStateData _data = new PageStateData();


        // === singleton instance ===

        public static PageStateService Instance { get; } = new PageStateService();


        // === constructor ===

        private PageStateService() { }


        // === public api ===

        // the saved compact size of a page, in dip; null when the page has never been in compact mode
        public CompactSize? GetCompactSize(string pageName)
        {
            return _data.CompactSizes.TryGetValue(pageName, out CompactSize? size) ? size : null;
        }

        public void SetCompactSize(string pageName, double width, double height)
        {
            _data.CompactSizes[pageName] = new CompactSize { Width = width, Height = height };
            Save();
        }

        // in dip; null until the display splitter first moves
        public double? ScientificDisplayHeight
        {
            get => _data.ScientificDisplayHeight;
            set
            {
                if (_data.ScientificDisplayHeight == value) return;

                _data.ScientificDisplayHeight = value;
                Save();
            }
        }

        // the saved pair of units of a converter; null when the converter has never shown a pair
        public UnitPair? GetConverterPair(string converter)
        {
            return _data.ConverterPairs.TryGetValue(converter, out UnitPair? pair) ? pair : null;
        }

        public void SetConverterPair(string converter, string from, string to)
        {
            UnitPair? saved = GetConverterPair(converter);
            if (saved != null && saved.From == from && saved.To == to) return;

            _data.ConverterPairs[converter] = new UnitPair { From = from, To = to };
            Save();
        }

        public bool IsConverterExtended(string converter)
        {
            return _data.ExtendedConverters.Contains(converter);
        }

        public void SetConverterExtended(string converter, bool extended)
        {
            if (IsConverterExtended(converter) == extended) return;

            if (extended) _data.ExtendedConverters.Add(converter);
            else _data.ExtendedConverters.Remove(converter);
            Save();
        }

        // takes over the loaded page state;
        // a null list, from a file edited by hand, falls back to the default
        public void LoadFromDisk(PageStateData loaded)
        {
            loaded.CompactSizes ??= new PageStateData().CompactSizes;
            loaded.ConverterPairs ??= new PageStateData().ConverterPairs;
            loaded.ExtendedConverters ??= new PageStateData().ExtendedConverters;

            _data = loaded;
        }

        private void Save()
        {
            PersistenceService.Instance.SavePageStateDebounced(_data);
        }
    }
}
