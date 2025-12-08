using System;
using System.Collections.Generic;

namespace CellarS.Backend.Models
{
    public class Course
    {
        public int CourseId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int EducatorId { get; set; }
        public DateTime CreatedAt { get; set; }
        public User Educator { get; set; }
        public ICollection<CourseStudent> CourseStudents { get; set; } = new List<CourseStudent>();
        public ICollection<Assignment> Assignments { get; set; } = new List<Assignment>();
    }

    public class CourseStudent
    {
        public int CourseStudentId { get; set; }
        public int CourseId { get; set; }
        public int StudentId { get; set; }
        public Course Course { get; set; }
        public User Student { get; set; }
    }

    public class Assignment
    {
        public int AssignmentId { get; set; }
        public int CourseId { get; set; }
        public int BookId { get; set; }
        public string QuestionText { get; set; } = string.Empty;
        public DateTime AssignedAt { get; set; }
        public DateTime? DueDate { get; set; }
        public Course Course { get; set; }
        public Book Book { get; set; }
        public ICollection<AssignmentSubmission> Submissions { get; set; } = new List<AssignmentSubmission>();
    }

    public class AssignmentSubmission
    {
        public int AssignmentSubmissionId { get; set; }
        public int AssignmentId { get; set; }
        public int StudentId { get; set; }
        public string AnswerText { get; set; } = string.Empty;
        public decimal? Score { get; set; }
        public string Feedback { get; set; } = string.Empty;
        public DateTime SubmittedAt { get; set; }
        public DateTime? GradedAt { get; set; }
        public Assignment Assignment { get; set; }
        public User Student { get; set; }
    }
}
