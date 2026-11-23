using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Moodly_2V.Models;
using Moodly_2V.Services.DataBase;

namespace Moodly_2V.Services
{
    /// <summary>
    /// Тонкая async-обёртка над локальной базой SQLite. Публичные сигнатуры
    /// оставлены прежними, чтобы страницы не пришлось переписывать, но теперь
    /// все заметки читаются и пишутся в MoodEntries внутри Moodly.db.
    /// </summary>
    public static class StorageService
    {
        public static Task<List<Note>> LoadNotesAsync()
            => Task.FromResult(MoodlyDataBase.GetNotes());

        public static Task AddNoteAsync(Note note)
        {
            MoodlyDataBase.AddNote(note);
            return Task.CompletedTask;
        }

        public static Task<bool> DeleteNoteAsync(Guid id)
            => Task.FromResult(MoodlyDataBase.DeleteNote(id));

        /// <summary>Newest note first, so the home screen can show the latest entry.</summary>
        public static Task<Note?> GetLatestAsync()
            => Task.FromResult<Note?>(MoodlyDataBase.GetLatestNote());

        public static Task ClearAllAsync()
        {
            MoodlyDataBase.ClearNotes();
            return Task.CompletedTask;
        }
    }
}
